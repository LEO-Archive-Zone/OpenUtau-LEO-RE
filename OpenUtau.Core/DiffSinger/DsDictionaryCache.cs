using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using K4os.Hash.xxHash;
using OpenUtau.Api;
using Serilog;

namespace OpenUtau.Core.DiffSinger {
    /// <summary>
    /// LEO 0.3.83: one parsed copy of each DiffSinger dictionary (dsdict*.yaml), shared by the
    /// phonemizer of every track and by the variance and pitch models. Before, each of them parsed
    /// the same YAML again, which made about a fifth of all memory garbage while rendering.
    /// Shared by content, so the copies a singer keeps in its main, dsvariance and dspitch folders
    /// are parsed once. A finished <see cref="G2pDictionary"/> is never changed, so sharing it is safe.
    /// Entries are weak: a dictionary no singer uses any more can be freed.
    /// </summary>
    public static class DsDictionaryCache {
        // File (path, size, time) -> content key, so an unchanged file isn't even read again.
        static readonly Dictionary<string, string> contentKeyByFile = new(StringComparer.Ordinal);
        // Content key -> dictionary.
        static readonly Dictionary<string, WeakReference<G2pDictionary>> cache = new(StringComparer.Ordinal);
        static readonly Dictionary<string, object> loadLocks = new(StringComparer.Ordinal);
        static int parseCount;

        /// <summary>
        /// The dictionary in <paramref name="path"/> with SP and AP added as vowels, parsed once
        /// for as long as some phonemizer or model still uses it. A changed file is parsed again.
        /// </summary>
        public static G2pDictionary Load(string path) {
            var info = new FileInfo(path);
            var fileKey = $"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
            lock (cache) {
                if (contentKeyByFile.TryGetValue(fileKey, out var known)
                    && cache.TryGetValue(known, out var weak) && weak.TryGetTarget(out var cached)) {
                    return cached;
                }
            }
            var bytes = File.ReadAllBytes(path);
            var contentKey = $"{XXH64.DigestOf(bytes):x16}|{bytes.Length}";
            object loadLock;
            lock (cache) {
                contentKeyByFile[fileKey] = contentKey;
                if (cache.TryGetValue(contentKey, out var weak) && weak.TryGetTarget(out var cached)) {
                    return cached;
                }
                if (!loadLocks.TryGetValue(contentKey, out loadLock)) {
                    loadLock = new object();
                    loadLocks[contentKey] = loadLock;
                }
            }
            // Tracks often set up at the same time: the first one parses, the others wait for it.
            lock (loadLock) {
                lock (cache) {
                    if (cache.TryGetValue(contentKey, out var weak) && weak.TryGetTarget(out var cached)) {
                        return cached;
                    }
                }
                var stopwatch = Stopwatch.StartNew();
                string fastCopy = FastCopyPath(contentKey);
                var dictionary = fastCopy == null ? null : TryReadFastCopy(fastCopy, contentKey);
                if (dictionary != null) {
                    Log.Information("Loaded DiffSinger dictionary {File} ({Size} KB) from its fast copy in {Ms} ms",
                        Path.GetFileName(path), bytes.Length / 1024, stopwatch.ElapsedMilliseconds);
                } else {
                    // Same decoding as File.ReadAllText: UTF-8 unless a byte order mark says otherwise.
                    string text;
                    using (var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true)) {
                        text = reader.ReadToEnd();
                    }
                    var builder = G2pDictionary.NewBuilder().Load(text);
                    text = null;
                    //SP and AP should always be vowel
                    builder.AddSymbol("SP", true);
                    builder.AddSymbol("AP", true);
                    dictionary = builder.Build();
                    lock (cache) {
                        parseCount++;
                    }
                    Log.Information("Parsed DiffSinger dictionary {File} ({Size} KB) in {Ms} ms; shared by every track and model using the same file",
                        Path.GetFileName(path), bytes.Length / 1024, stopwatch.ElapsedMilliseconds);
                    if (fastCopy != null && bytes.Length >= FastCopyMinBytes) {
                        WriteFastCopy(fastCopy, contentKey, dictionary);
                    }
                }
                lock (cache) {
                    var dead = new List<string>();
                    foreach (var pair in cache) {
                        if (!pair.Value.TryGetTarget(out _)) {
                            dead.Add(pair.Key);
                        }
                    }
                    foreach (var k in dead) {
                        cache.Remove(k);
                        loadLocks.Remove(k);
                    }
                    var staleFiles = new List<string>();
                    foreach (var pair in contentKeyByFile) {
                        if (pair.Value != contentKey && !cache.ContainsKey(pair.Value)) {
                            staleFiles.Add(pair.Key);
                        }
                    }
                    foreach (var k in staleFiles) {
                        contentKeyByFile.Remove(k);
                    }
                    cache[contentKey] = new WeakReference<G2pDictionary>(dictionary);
                    loadLocks[contentKey] = loadLock;
                }
                return dictionary;
            }
        }

        // ---- Fast copies: the parsed dictionary saved in the cache folder, named by content. ----

        const uint FastCopyMagic = 0x4344454C; // "LEDC"
        const int FastCopyVersion = 1;
        /// <summary>Smaller dictionaries parse quickly enough; no fast copy for them. Tests lower it.</summary>
        public static int FastCopyMinBytes { get; set; } = 256 * 1024;

        /// <summary>Folder for fast copies; null means the app's cache folder. Set by tests.</summary>
        public static string FastCopyFolder { get; set; }

        static string FastCopyPath(string contentKey) {
            try {
                var folder = FastCopyFolder ?? PathManager.Inst.CachePath;
                if (string.IsNullOrEmpty(folder)) {
                    return null;
                }
                return Path.Combine(folder, $"dsdict-{contentKey.Replace('|', '-')}.leodict");
            } catch (Exception e) {
                Log.Warning(e, "No folder for DiffSinger dictionary fast copies");
                return null;
            }
        }

        static G2pDictionary TryReadFastCopy(string file, string contentKey) {
            if (!File.Exists(file)) {
                return null;
            }
            try {
                using var stream = new BufferedStream(File.OpenRead(file), 1 << 16);
                using var reader = new BinaryReader(stream, Encoding.UTF8);
                if (reader.ReadUInt32() != FastCopyMagic || reader.ReadInt32() != FastCopyVersion
                    || reader.ReadString() != contentKey) {
                    return null;
                }
                var dictionary = G2pDictionary.ReadBinary(reader);
                if (reader.ReadUInt32() != FastCopyMagic) {
                    throw new InvalidDataException("Missing end marker.");
                }
                return dictionary;
            } catch (Exception e) {
                // A damaged or cut-off copy: parse the YAML as usual and write a new one.
                Log.Warning(e, "Ignoring damaged DiffSinger dictionary fast copy {File}", Path.GetFileName(file));
                return null;
            }
        }

        static void WriteFastCopy(string file, string contentKey, G2pDictionary dictionary) {
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                using (var stream = new BufferedStream(File.Create(temp), 1 << 16))
                using (var writer = new BinaryWriter(stream, Encoding.UTF8)) {
                    writer.Write(FastCopyMagic);
                    writer.Write(FastCopyVersion);
                    writer.Write(contentKey);
                    dictionary.WriteBinary(writer);
                    writer.Write(FastCopyMagic);
                }
                File.Move(temp, file, overwrite: true);
            } catch (Exception e) {
                Log.Warning(e, "Could not save a fast copy of a DiffSinger dictionary");
                try { File.Delete(temp); } catch { }
            }
        }

        /// <summary>Number of dictionaries still in use, for tests.</summary>
        public static int CountAlive() {
            lock (cache) {
                int n = 0;
                foreach (var weak in cache.Values) {
                    if (weak.TryGetTarget(out _)) n++;
                }
                return n;
            }
        }

        /// <summary>How many times a dictionary was actually parsed since start, for tests.</summary>
        public static int ParseCount {
            get { lock (cache) { return parseCount; } }
        }
    }
}

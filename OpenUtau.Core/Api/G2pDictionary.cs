using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenUtau.Api {
    public class G2pDictionary : IG2p {
        /// <summary>
        /// Dictionaries are stored as a trie for compact footprint and quick access.
        /// See https://en.wikipedia.org/wiki/Trie.
        /// </summary>
        class TrieNode {
            public Dictionary<char, TrieNode> children = new Dictionary<char, TrieNode>();
            public string[] symbols;
        }

        TrieNode root;
        Dictionary<string, bool> phonemeSymbols; // (phoneme, isVowel)
        HashSet<string> glideSymbols;

        G2pDictionary(TrieNode root, Dictionary<string, bool> phonemeSymbols, HashSet<string> glideSymbols) {
            this.root = root;
            this.phonemeSymbols = phonemeSymbols;
            this.glideSymbols = glideSymbols;
        }

        // LEO 0.3.83: a compact binary copy of a finished dictionary, so huge DiffSinger
        // dictionaries (tens of MB of YAML, ~10 s to parse) load in a fraction of a second
        // the next time. Phonemes are stored as indexes into the symbol list, so the loaded
        // dictionary shares one string per symbol.

        /// <summary>Writes this dictionary exactly as it is: symbols, glides and every entry.</summary>
        internal void WriteBinary(BinaryWriter writer) {
            var symbols = phonemeSymbols.Keys.ToArray();
            var index = new Dictionary<string, int>(symbols.Length);
            writer.Write7BitEncodedInt(symbols.Length);
            for (int i = 0; i < symbols.Length; ++i) {
                index[symbols[i]] = i;
                writer.Write(symbols[i]);
                writer.Write(phonemeSymbols[symbols[i]]);
            }
            writer.Write7BitEncodedInt(glideSymbols.Count);
            foreach (var glide in glideSymbols) {
                writer.Write(glide);
            }
            var stack = new Stack<TrieNode>();
            stack.Push(root);
            while (stack.Count > 0) {
                var node = stack.Pop();
                if (node.symbols == null) {
                    writer.Write7BitEncodedInt(0);
                } else {
                    // Count + 1, so 0 can mean "no entry ends here".
                    writer.Write7BitEncodedInt(node.symbols.Length + 1);
                    foreach (var symbol in node.symbols) {
                        if (!index.TryGetValue(symbol, out int i)) {
                            throw new InvalidDataException($"Entry uses unknown symbol \"{symbol}\".");
                        }
                        writer.Write7BitEncodedInt(i);
                    }
                }
                writer.Write7BitEncodedInt(node.children.Count);
                // Children are written in this order and read back in the same order (depth first).
                var children = node.children.ToArray();
                foreach (var pair in children) {
                    writer.Write((ushort)pair.Key);
                }
                for (int c = children.Length - 1; c >= 0; --c) {
                    stack.Push(children[c].Value);
                }
            }
        }

        /// <summary>Reads a dictionary written by <see cref="WriteBinary"/>.</summary>
        internal static G2pDictionary ReadBinary(BinaryReader reader) {
            int symbolCount = reader.Read7BitEncodedInt();
            var symbols = new string[symbolCount];
            var phonemeSymbols = new Dictionary<string, bool>(symbolCount);
            for (int i = 0; i < symbolCount; ++i) {
                symbols[i] = reader.ReadString();
                phonemeSymbols[symbols[i]] = reader.ReadBoolean();
            }
            int glideCount = reader.Read7BitEncodedInt();
            var glideSymbols = new HashSet<string>(glideCount);
            for (int i = 0; i < glideCount; ++i) {
                glideSymbols.Add(reader.ReadString());
            }
            var root = new TrieNode();
            var stack = new Stack<TrieNode>();
            stack.Push(root);
            while (stack.Count > 0) {
                var node = stack.Pop();
                int symbolsPlusOne = reader.Read7BitEncodedInt();
                if (symbolsPlusOne > 0) {
                    var entry = new string[symbolsPlusOne - 1];
                    for (int i = 0; i < entry.Length; ++i) {
                        entry[i] = symbols[reader.Read7BitEncodedInt()];
                    }
                    node.symbols = entry;
                }
                int childCount = reader.Read7BitEncodedInt();
                if (childCount > 0) {
                    var children = new TrieNode[childCount];
                    for (int c = 0; c < childCount; ++c) {
                        children[c] = new TrieNode();
                        node.children.Add((char)reader.ReadUInt16(), children[c]);
                    }
                    for (int c = childCount - 1; c >= 0; --c) {
                        stack.Push(children[c]);
                    }
                }
            }
            return new G2pDictionary(root, phonemeSymbols, glideSymbols);
        }

        public bool IsValidSymbol(string symbol) {
            return phonemeSymbols.ContainsKey(symbol);
        }

        public bool IsVowel(string symbol) {
            return phonemeSymbols.TryGetValue(symbol, out var isVowel) && isVowel;
        }

        public bool IsGlide(string symbol) {
            return glideSymbols.Contains(symbol);
        }

        public string[] Query(string grapheme) {
            return QueryTrie(root, grapheme, 0);
        }

        public string[] UnpackHint(string hint, char separator = ' ') {
            return hint.Split(separator)
                .Where(s => phonemeSymbols.ContainsKey(s))
                .ToArray();
        }

        string[] QueryTrie(TrieNode node, string word, int index) {
            if (index == word.Length) {
                if (node.symbols == null) {
                    return null;
                }
                return node.symbols.Clone() as string[];
            }
            if (node.children.TryGetValue(word[index], out var child)) {
                return QueryTrie(child, word, index + 1);
            }
            return null;
        }

        public class Builder {
            TrieNode root;
            Dictionary<string, bool> phonemeSymbols; // (phoneme, isVowel)
            HashSet<string> glideSymbols;

            internal Builder() {
                root = new TrieNode();
                phonemeSymbols = new Dictionary<string, bool>();
                glideSymbols = new HashSet<string>();
            }

            /// <summary>
            /// Add valid symbols of dictionary.
            /// </summary>
            public Builder AddSymbol(string symbol, string type) {
                phonemeSymbols[symbol] = type == "vowel";
                if(type == "semivowel" || type == "liquid") {
                    glideSymbols.Add(symbol);
                } else {
                    glideSymbols.Remove(symbol);
                }
                return this;
            }
            public Builder AddSymbol(string symbol, bool isVowel) {
                phonemeSymbols[symbol] = isVowel;
                return this;
            }
            public Builder AddSymbol(string symbol, bool isVowel, bool isGlide) {
                phonemeSymbols[symbol] = isVowel;
                if (isGlide && !isVowel) {
                    glideSymbols.Add(symbol);
                } else {
                    glideSymbols.Remove(symbol);
                }
                return this;
            }

            /// <summary>
            /// Must finish adding symbols before adding entries, otherwise symbols get ignored.
            /// </summary>
            public Builder AddEntry(string grapheme, IEnumerable<string> symbols) {
                BuildTrie(root, grapheme, 0, symbols);
                return this;
            }

            void BuildTrie(TrieNode node, string grapheme, int index, IEnumerable<string> symbols) {
                if (index == grapheme.Length) {
                    node.symbols = symbols
                        .Where(symbol => phonemeSymbols.ContainsKey(symbol))
                        .ToArray();
                    return;
                }
                if (!node.children.TryGetValue(grapheme[index], out var child)) {
                    child = new TrieNode();
                    node.children[grapheme[index]] = child;
                }
                BuildTrie(child, grapheme, index + 1, symbols);
            }

            public Builder Load(string input) {
                var data = Core.Yaml.DefaultDeserializer.Deserialize<G2pDictionaryData>(input);
                return Load(data);
            }

            public Builder Load(TextReader textReader) {
                var data = Core.Yaml.DefaultDeserializer.Deserialize<G2pDictionaryData>(textReader);
                return Load(data);
            }

            public Builder Load(G2pDictionaryData data){
                if (data.symbols != null) {
                    foreach (var symbolData in data.symbols) {
                        AddSymbol(symbolData.symbol, symbolData.type);
                    }
                }
                if (data.entries != null) {
                    foreach (var entry in data.entries) {
                        AddEntry(entry.grapheme, entry.phonemes);
                    }
                }
                return this;
            }

            public G2pDictionary Build() {
                return new G2pDictionary(root, phonemeSymbols, glideSymbols);
            }
        }

        public static Builder NewBuilder() {
            return new Builder();
        }
    }
}

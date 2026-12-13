using System;
using System.IO;
using System.Runtime.InteropServices;
using K4os.Hash.xxHash;

namespace OpenUtau.Core.Util {
    /// <summary>
    /// LEO 0.3.83: a write-only stream that feeds everything written to it into an XXH64 hash.
    /// Put a <see cref="BinaryWriter"/> on it instead of on a <see cref="MemoryStream"/>, and
    /// <see cref="Digest"/> gives the same value as <c>XXH64.DigestOf(memoryStream.ToArray())</c>
    /// would, without the growing buffer and the final copy.
    /// </summary>
    public sealed class XxHashStream : Stream {
        readonly XXH64 hasher = new XXH64();
        long length;

        /// <summary>The hash of all bytes written so far.</summary>
        public ulong Digest() => hasher.Digest();

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => length;
        public override long Position {
            get => length;
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count) {
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer) {
            hasher.Update(buffer);
            length += buffer.Length;
        }

        public override void WriteByte(byte value) {
            Span<byte> one = stackalloc byte[1];
            one[0] = value;
            Write(one);
        }

        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    /// <summary>
    /// Writes whole arrays with one call; the bytes are the same as writing each value with
    /// <see cref="BinaryWriter.Write(float)"/> / <see cref="BinaryWriter.Write(int)"/> (little-endian).
    /// </summary>
    public static class BinaryWriterArrays {
        public static void WriteValues(this BinaryWriter writer, float[] values) {
            if (BitConverter.IsLittleEndian) {
                writer.Write(MemoryMarshal.AsBytes(values.AsSpan()));
            } else {
                foreach (var v in values) {
                    writer.Write(v);
                }
            }
        }

        public static void WriteValues(this BinaryWriter writer, int[] values) {
            if (BitConverter.IsLittleEndian) {
                writer.Write(MemoryMarshal.AsBytes(values.AsSpan()));
            } else {
                foreach (var v in values) {
                    writer.Write(v);
                }
            }
        }
    }
}

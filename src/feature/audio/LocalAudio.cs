using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading;

namespace ProbablyOverhaul.Audio;

/// <summary>Auto predecodes at most 4 MiB of floating-point PCM. Larger sounds stream per playback.</summary>
public enum AudioLoadMode { Auto, Predecode, RuntimeDecode }

/// <summary>The caller owns the stream. Frames are per channel. Read returns interleaved sample counts.</summary>
public interface IAudioSampleReader : IDisposable
{
    int Channels { get; }
    int SampleRate { get; }
    long Frames { get; }
    int Read(float[] buffer, int offset, int count);
    void Seek(long frame);
}

public delegate IAudioSampleReader AudioDecoder(Stream encoded);

internal sealed class LocalAudio
{
    internal const int PredecodeLimit = 4 * 1024 * 1024;
    internal readonly int Frames, Channels, SampleRate;
    internal readonly float[] Samples;
    internal bool Streaming => Samples == null;
    private readonly Func<Stream> open;
    private readonly AudioDecoder decoder;

    private LocalAudio(Func<Stream> open, AudioDecoder decoder, IAudioSampleReader reader, AudioLoadMode mode, CancellationToken token)
    {
        Channels = reader.Channels; SampleRate = reader.SampleRate; Frames = checked((int)reader.Frames);
        if (Channels is < 1 or > 8 || Frames <= 0 || SampleRate <= 0) throw new InvalidDataException("Invalid audio dimensions.");
        long samples = (long)Frames * Channels;
        if (mode == AudioLoadMode.RuntimeDecode || mode == AudioLoadMode.Auto && samples * sizeof(float) > PredecodeLimit)
        { this.open = open; this.decoder = decoder; return; }
        if (mode != AudioLoadMode.Predecode && mode != AudioLoadMode.Auto) throw new ArgumentOutOfRangeException(nameof(mode));
        Samples = new float[checked((int)samples)];
        int block = 4096 * Channels;
        for (int offset = 0; offset < Samples.Length;)
        {
            token.ThrowIfCancellationRequested();
            int count = reader.Read(Samples, offset, Math.Min(block, Samples.Length - offset));
            if (count <= 0) throw new EndOfStreamException("Incomplete audio frames.");
            offset += count;
        }
    }
    internal static LocalAudio Prepare(Func<Stream> open, AudioDecoder decoder, AudioLoadMode mode, CancellationToken token)
    {
        using var stream = new CancellableInput(open(), token);
        using var reader = decoder(stream);
        token.ThrowIfCancellationRequested();
        return new LocalAudio(open, decoder, reader, mode, token);
    }
    internal IAudioSampleReader Open(CancellationToken token, out Stream file)
    {
        token.ThrowIfCancellationRequested();
        file = new CancellableInput(open(), token);
        try { return decoder(file); } catch { file.Dispose(); throw; }
    }

    internal static IAudioSampleReader Vorbis(Stream stream) => new VorbisFile(stream);
    internal static IAudioSampleReader Mpeg(Stream stream) => new MpegFile(stream);
    internal static IAudioSampleReader Wave(Stream stream) => new WaveFile(stream);

    // A codec can scan the container inside its constructor or seek. Cancellation reaches those reads too.
    private sealed class CancellableInput : Stream
    {
        private readonly Stream stream;
        private readonly CancellationToken token;
        internal CancellableInput(Stream stream, CancellationToken token) { this.stream = stream; this.token = token; }
        public override bool CanRead => stream.CanRead;
        public override bool CanSeek => stream.CanSeek;
        public override bool CanWrite => false;
        public override long Length => stream.Length;
        public override long Position { get => stream.Position; set { token.ThrowIfCancellationRequested(); stream.Position = value; } }
        public override int Read(byte[] bytes, int offset, int count) { token.ThrowIfCancellationRequested(); return stream.Read(bytes, offset, count); }
        public override int Read(Span<byte> bytes) { token.ThrowIfCancellationRequested(); return stream.Read(bytes); }
        public override int ReadByte() { token.ThrowIfCancellationRequested(); return stream.ReadByte(); }
        public override long Seek(long offset, SeekOrigin origin) { token.ThrowIfCancellationRequested(); return stream.Seek(offset, origin); }
        public override void Flush() { }
        public override void SetLength(long length) => throw new NotSupportedException();
        public override void Write(byte[] bytes, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) stream.Dispose(); base.Dispose(disposing); }
    }

    private sealed class VorbisFile : IAudioSampleReader
    {
        private readonly NVorbis.VorbisReader reader;
        internal VorbisFile(Stream stream) => reader = new NVorbis.VorbisReader(stream, false);
        public int Channels => reader.Channels;
        public int SampleRate => reader.SampleRate;
        public long Frames => reader.TotalSamples;
        public void Seek(long frame) => reader.SamplePosition = frame;
        public int Read(float[] buffer, int offset, int count) => reader.ReadSamples(buffer, offset, count);
        public void Dispose() => reader.Dispose();
    }
    private sealed class MpegFile : IAudioSampleReader
    {
        private readonly NLayer.MpegFile reader;
        internal MpegFile(Stream stream) => reader = new NLayer.MpegFile(stream);
        public int Channels => reader.Channels;
        public int SampleRate => reader.SampleRate;
        public long Frames => reader.Length / (Channels * sizeof(float));
        public void Seek(long frame) => reader.Position = frame * Channels * sizeof(float);
        public int Read(float[] buffer, int offset, int count) => reader.ReadSamples(buffer, offset, count);
        public void Dispose() => reader.Dispose();
    }
    private sealed class WaveFile : IAudioSampleReader
    {
        private readonly Stream input;
        private readonly int stride, format;
        private readonly long start, end;
        private readonly byte[] scratch;
        public int Channels { get; }
        public int SampleRate { get; }
        public long Frames => (end - start) / (stride * Channels);
        internal WaveFile(Stream stream)
        {
            input = stream;
            using var header = new BinaryReader(stream, System.Text.Encoding.ASCII, true);
            if (header.ReadUInt32() != 0x46464952) throw new InvalidDataException("Expected RIFF.");
            long limit = header.ReadUInt32() + 8L;
            if (limit > stream.Length || header.ReadUInt32() != 0x45564157) throw new InvalidDataException("Invalid WAVE header.");
            int bits = 0, alignment = 0;
            while (stream.Position <= limit - 8)
            {
                uint kind = header.ReadUInt32(), size = header.ReadUInt32();
                long next = stream.Position + size;
                if (next > limit) throw new InvalidDataException("Truncated WAVE chunk.");
                if (kind == 0x20746d66 && size >= 16)
                {
                    format = header.ReadUInt16(); Channels = header.ReadUInt16(); SampleRate = header.ReadInt32();
                    header.ReadUInt32(); alignment = header.ReadUInt16(); bits = header.ReadUInt16();
                }
                else if (kind == 0x61746164) { start = stream.Position; end = next; }
                stream.Position = next + (size & 1);
            }
            stride = bits / 8;
            if (!(format == 1 && bits is 8 or 16 or 24 or 32 || format == 3 && bits == 32) ||
                Channels is < 1 or > 8 || SampleRate <= 0 || alignment != Channels * stride || end <= start ||
                (end - start) % alignment != 0) throw new InvalidDataException("Invalid or unsupported PCM WAVE.");
            scratch = new byte[4096 * alignment];
            Seek(0);
        }
        public void Seek(long frame) => input.Position = checked(start + frame * stride * Channels);
        public int Read(float[] buffer, int offset, int count)
        {
            int bytes = (int)Math.Min(end - input.Position, Math.Min((long)count * stride, scratch.Length));
            for (int n = 0; n < bytes;)
            {
                int read = input.Read(scratch, n, bytes - n);
                if (read == 0) throw new EndOfStreamException();
                n += read;
            }
            for (int i = 0; i < bytes; i += stride)
            {
                var word = scratch.AsSpan(i, stride);
                buffer[offset++] = stride switch {
                    1 => (word[0] - 128) / 128f,
                    2 => BinaryPrimitives.ReadInt16LittleEndian(word) / 32768f,
                    3 => ((word[0] << 8) | (word[1] << 16) | (word[2] << 24)) / 2147483648f,
                    _ when format == 3 => BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(word)),
                    _ => BinaryPrimitives.ReadInt32LittleEndian(word) / 2147483648f
                };
            }
            return bytes / stride;
        }
        public void Dispose() { }
    }
}

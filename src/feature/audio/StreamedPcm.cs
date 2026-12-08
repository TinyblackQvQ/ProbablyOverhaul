using System;
using System.IO;
using System.Threading;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Audio;

/// <summary>One playback cursor. Only the worker opens, seeks and reads the decoder.</summary>
internal sealed class StreamedPcm : IDisposable
{
    internal const int BufferFrames = 32768;
    private readonly object gate = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly LocalAudio audio;
    private readonly float[] ring, block;
    private Stream file;
    private IAudioSampleReader reader;
    private int head, count, generation, seekFrame;
    private int workerGeneration = -1;
    private long nextSample;
    private bool working, eof, disposed;
    private Exception error;

    internal StreamedPcm(LocalAudio audio)
    {
        this.audio = audio;
        ring = new float[BufferFrames * audio.Channels];
        block = new float[4096 * audio.Channels];
    }
    internal bool Pump()
    {
        bool runSynchronously = false;
        lock (gate)
        {
            if (error != null) throw new InvalidDataException("Stream decoder failed.", error);
            if (!disposed && !working && !eof && count <= ring.Length / 2)
            {
                working = true;
                if (!BackgroundWork.TryRun(_ => Fill()))
                    runSynchronously = true;
            }
            if (!runSynchronously) return count >= ring.Length / 2 || eof;
        }
        Fill();
        lock (gate)
        {
            if (error != null) throw new InvalidDataException("Stream decoder failed.", error);
            return count >= ring.Length / 2 || eof;
        }
    }
    private void Fill()
    {
        try
        {
            reader ??= audio.Open(lifetime.Token, out file);
            while (true)
            {
                int version, frame, available;
                lock (gate)
                {
                    if (disposed) return;
                    version = generation; frame = seekFrame; available = ring.Length - count;
                }
                if (available < block.Length) return;
                if (version != workerGeneration)
                {
                    if (workerGeneration != -1 || frame != 0) reader.Seek(frame);
                    workerGeneration = version;
                }
                int read = reader.Read(block, 0, block.Length);
                lock (gate)
                {
                    if (disposed) return;
                    if (generation != version) continue;
                    if (read == 0) { eof = true; return; }
                    int tail = (head + count) % ring.Length;
                    int first = Math.Min(ring.Length - tail, read);
                    Array.Copy(block, 0, ring, tail, first);
                    Array.Copy(block, first, ring, 0, read - first);
                    count += read;
                }
            }
        }
        catch (Exception failure) { lock (gate) error = failure; }
        finally
        {
            lock (gate)
            {
                working = false;
                if (disposed) CloseReader();
            }
        }
    }
    // Unity mixer callback. Copies from a bounded ring and writes silence during starvation.
    internal void Read(float[] output)
    {
        lock (gate)
        {
            int take = Math.Min(count, output.Length), first = Math.Min(take, ring.Length - head);
            Array.Copy(ring, head, output, 0, first);
            Array.Copy(ring, 0, output, first, take - first);
            Array.Clear(output, take, output.Length - take);
            head = (head + take) % ring.Length; count -= take;
            nextSample += take;
        }
    }
    internal void Seek(int frame)
    {
        lock (gate)
        {
            if (nextSample == (long)frame * audio.Channels) return;
            nextSample = (long)frame * audio.Channels;
            generation++; seekFrame = frame;
            head = count = 0; eof = false;
        }
    }
    private void CloseReader()
    {
        try { reader?.Dispose(); } finally { file?.Dispose(); reader = null; file = null; lifetime.Dispose(); }
    }
    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true; lifetime.Cancel();
            if (!working) CloseReader();
        }
    }
}

namespace Tafs.Core.Voice;

/// <summary>
/// One audio graph's frame reads and its close, under one lock: a close waits for a quantum already reading to finish,
/// and once closed no read runs, so a graph is never disposed under a frame the audio thread is still reading.
/// </summary>
public sealed class QuantumGuard
{
    readonly object reading = new();
    bool closed;

    /// <summary>The quantum's read, unless the graph is closed: false then, and nothing ran.</summary>
    public bool Read(Action read)
    {
        lock (reading)
        {
            if (closed) return false;
            read();
            return true;
        }
    }

    /// <summary>No read from now on: returns once any read in progress is done, so the graph can be disposed.</summary>
    public void Close()
    {
        lock (reading) closed = true;
    }
}

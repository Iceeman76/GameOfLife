namespace GameOfLife.Simulation;

internal sealed class BoardHistory
{
    private const int MaximumFrames = 240;
    private const int MaximumBytes = 24 * 1024 * 1024;
    private readonly List<Frame> frames = [];
    private long bytes;

    public int Position { get; private set; }
    public int LastIndex => frames.Count - 1;

    public void Reset(LifeBoard board)
    {
        frames.Clear();
        bytes = 0;
        Position = 0;
        Add(board, false);
    }

    public void Add(LifeBoard board, bool exploded)
    {
        var size = board.Cells.Length + (long)board.OutsidePopulation * sizeof(long);

        if (size > MaximumBytes)
        {
            frames.Clear();
            bytes = 0;
            Position = 0;

            return;
        }

        while (frames.Count > Position + 1)
        {
            RemoveAt(LastIndex);
        }

        while (frames.Count >= MaximumFrames || bytes + size > MaximumBytes)
        {
            RemoveAt(0);
        }

        frames.Add(new Frame(board.CaptureState(), exploded, size));
        bytes += size;
        Position = LastIndex;
    }

    public bool Restore(LifeBoard board, int position)
    {
        Position = position;
        var frame = frames[position];
        board.RestoreState(frame.State);

        return frame.Exploded;
    }

    private void RemoveAt(int index)
    {
        bytes -= frames[index].Size;
        frames.RemoveAt(index);
    }

    private sealed record Frame(LifeBoard.State State, bool Exploded, long Size);
}

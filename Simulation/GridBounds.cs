namespace GameOfLife.Simulation;

internal readonly record struct GridBounds(long Left, long Top, long Right, long Bottom)
{
    public bool Contains(int column, int row) => column >= Left && column <= Right && row >= Top && row <= Bottom;

    public bool IsOnEdge(int column, int row)
        => Contains(column, row) && (column == Left || column == Right || row == Top || row == Bottom);
}

using System.Runtime.InteropServices;

namespace GameOfLife.Simulation;

public sealed record PatternShape(byte[] Cells, int Columns, int Rows)
{
    public int Population => Cells.Length / (2 * sizeof(int));

    internal static PatternShape Capture(LifeBoard board)
    {
        if (board.Population is 0)
        {
            return new PatternShape([], 0, 0);
        }

        var bytes = new byte[board.Population * 2 * sizeof(int)];
        var coordinates = MemoryMarshal.Cast<byte, int>(bytes);
        var left = int.MaxValue;
        var top = int.MaxValue;
        var right = int.MinValue;
        var bottom = int.MinValue;
        var index = 0;

        foreach (var (column, row) in board.LiveCells)
        {
            coordinates[index++] = column;
            coordinates[index++] = row;
            left = Math.Min(left, column);
            top = Math.Min(top, row);
            right = Math.Max(right, column);
            bottom = Math.Max(bottom, row);
        }

        for (var offset = 0; offset < coordinates.Length; offset += 2)
        {
            coordinates[offset] -= left;
            coordinates[offset + 1] -= top;
        }

        return new PatternShape(bytes, right - left + 1, bottom - top + 1);
    }

    internal PatternShape Transform(bool rotate)
    {
        var transformed = (byte[])Cells.Clone();
        var coordinates = MemoryMarshal.Cast<byte, int>(transformed);

        for (var index = 0; index < coordinates.Length; index += 2)
        {
            var column = coordinates[index];
            var row = coordinates[index + 1];
            coordinates[index] = rotate ? Rows - 1 - row : Columns - 1 - column;
            coordinates[index + 1] = rotate ? column : row;
        }

        return new PatternShape(transformed, rotate ? Rows : Columns, rotate ? Columns : Rows);
    }
}

using System.Runtime.InteropServices;

namespace GameOfLife.Simulation;

public sealed class LifeBoard(int columns, int rows, bool wrapEdges = false)
{
    private static readonly CoordinateComparer CellComparer = new();
    private static readonly HashSet<int> GliderPhases =
    [
        0b111_100_010, 0b111_001_010, 0b011_101_001, 0b110_101_100,
        0b010_001_111, 0b010_100_111, 0b100_101_110, 0b001_101_011,
        0b010_110_101, 0b010_011_101, 0b110_011_100, 0b011_110_001,
        0b101_011_010, 0b101_110_010, 0b001_110_011, 0b100_011_110
    ];
    private static readonly (int Column, int Row)[] NeighborOffsets =
    [
        (-1, -1), (0, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (0, 1), (1, 1)
    ];

    private byte[] cells = new byte[columns * rows];
    private byte[] nextCells = new byte[columns * rows];
    private HashSet<long> outsideCells = new(CellComparer);
    private HashSet<long> nextOutsideCells = new(CellComparer);
    private readonly Dictionary<long, byte> outsideNeighbors = new(CellComparer);
    private readonly HashSet<(int Column, int Row)> edgeGliderCells = [];
    private readonly HashSet<(int Column, int Row)> edgeSparks = [];

    public int Columns { get; } = columns;
    public int Rows { get; } = rows;
    public int Generation { get; private set; }
    public int Population { get; private set; }
    public int OutsidePopulation => outsideCells.Count;
    public byte[] Cells => cells;
    internal HashSet<(int Column, int Row)>? ExplosionCells { get; set; }
    public bool WrapEdges
    {
        get;
        set
        {
            field = value;

            if (value)
            {
                Population -= outsideCells.Count;
                outsideCells.Clear();
            }
        }
    } = wrapEdges;

    public IEnumerable<(int Column, int Row)> LiveCells
    {
        get
        {
            for (var index = 0; index < cells.Length; index++)
            {
                if (cells[index] is 1)
                {
                    yield return (index % Columns, index / Columns);
                }
            }

            foreach (var cell in OutsideLiveCells)
            {
                yield return cell;
            }
        }
    }

    public IEnumerable<(int Column, int Row)> OutsideLiveCells
    {
        get
        {
            foreach (var cell in outsideCells)
            {
                yield return ((int)(cell >> 32), (int)cell);
            }
        }
    }

    internal void RestoreGeneration(int generation) => Generation = generation;

    internal State CaptureState() => new((byte[])cells.Clone(), outsideCells.ToArray(), WrapEdges, Generation, Population);

    internal void RestoreState(State state)
    {
        state.Cells.CopyTo(cells, 0);
        WrapEdges = state.WrapEdges;
        outsideCells.Clear();
        outsideCells.UnionWith(state.OutsideCells);
        Generation = state.Generation;
        Population = state.Population;
    }

    public LifeBoard Copy()
    {
        var copy = new LifeBoard(Columns, Rows, WrapEdges);

        foreach (var cell in LiveCells)
        {
            copy.Toggle(cell.Column, cell.Row);
        }

        copy.RestoreGeneration(Generation);

        return copy;
    }

    public bool IsAlive(int column, int row) => IsVisible(column, row) ? cells[row * Columns + column] is 1 : outsideCells.Contains(CellKey(column, row));

    public void Toggle(int column, int row)
    {
        if (IsVisible(column, row) is false)
        {
            if (outsideCells.Remove(CellKey(column, row)))
            {
                Population--;
            }
            else
            {
                outsideCells.Add(CellKey(column, row));
                Population++;
            }

            return;
        }

        var index = row * Columns + column;
        cells[index] ^= 1;
        Population += cells[index] is 1 ? 1 : -1;
    }

    public void Clear()
    {
        Array.Clear(cells);
        outsideCells.Clear();
        Generation = 0;
        Population = 0;
    }

    public bool ExplodeStillLifes()
    {
        var unvisited = LiveCells.ToHashSet();
        var stillLifeCells = new HashSet<(int Column, int Row)>();
        var component = new List<(int Column, int Row)>();

        foreach (var cell in LiveCells)
        {
            if (unvisited.Remove(cell) is false)
            {
                continue;
            }

            if (IsStillLife(cell, unvisited, component))
            {
                stillLifeCells.UnionWith(component);
            }

            component.Clear();
        }

        if (stillLifeCells.Count is 0)
        {
            return false;
        }

        var sparks = new HashSet<(int Column, int Row)>();
        PrepareExplosion(stillLifeCells, sparks);
        LightSparks(sparks);

        return true;
    }

    private bool IsStillLife((int Column, int Row) start, HashSet<(int Column, int Row)> unvisited, List<(int Column, int Row)> component)
    {
        var stable = true;
        component.Add(start);

        for (var index = 0; index < component.Count; index++)
        {
            var (column, row) = component[index];
            stable = stable && CountNeighbors(column, row) is 2 or 3;

            foreach (var (columnOffset, rowOffset) in NeighborOffsets)
            {
                var neighbor = PatternCoordinates(column + columnOffset, row + rowOffset);

                if (unvisited.Remove(neighbor))
                {
                    component.Add(neighbor);
                }
                else if (stable && IsAlive(neighbor.Column, neighbor.Row) is false)
                {
                    stable = CountNeighbors(neighbor.Column, neighbor.Row) is not 3;
                }
            }
        }

        return stable;
    }

    public void Randomize(Random random)
    {
        Clear();

        for (var index = 0; index < cells.Length; index++)
        {
            cells[index] = random.NextDouble() < 0.28 ? (byte)1 : (byte)0;
            Population += cells[index];
        }
    }

    public void Load(Pattern pattern)
    {
        Clear();
        var left = (Columns - pattern.Rows[0].Length) / 2;
        var top = (Rows - pattern.Rows.Count) / 2;

        for (var row = 0; row < pattern.Rows.Count; row++)
        {
            var patternRow = pattern.Rows[row];

            for (var column = 0; column < patternRow.Length; column++)
            {
                if (patternRow[column] is 'O')
                {
                    Toggle(left + column, top + row);
                }
            }
        }
    }

    public void Advance(bool stopGlidersAtEdges = false) => Advance(stopGlidersAtEdges, new GridBounds(0, 0, Columns - 1, Rows - 1));

    internal void Advance(bool stopGlidersAtEdges, GridBounds bounds)
    {
        if (stopGlidersAtEdges)
        {
            PrepareEdgeExplosions(bounds);
        }

        var population = 0;
        outsideNeighbors.Clear();

        foreach (var cell in outsideCells)
        {
            CountOutsideNeighbors((int)(cell >> 32), (int)cell);
        }

        for (var row = 0; row < Rows; row++)
        {
            var rowStart = row * Columns;
            var aboveStart = (row is 0 ? Rows - 1 : row - 1) * Columns;
            var belowStart = (row == Rows - 1 ? 0 : row + 1) * Columns;

            for (var column = 0; column < Columns; column++)
            {
                var left = column is 0 ? Columns - 1 : column - 1;
                var right = column == Columns - 1 ? 0 : column + 1;
                var index = rowStart + column;
                var neighbors = WrapEdges || (row > 0 && row < Rows - 1 && column > 0 && column < Columns - 1)
                    ? cells[aboveStart + left] + cells[aboveStart + column] + cells[aboveStart + right]
                    + cells[rowStart + left] + cells[rowStart + right]
                    + cells[belowStart + left] + cells[belowStart + column] + cells[belowStart + right]
                    : CountNeighbors(column, row);

                if (WrapEdges is false && cells[index] is 1 && (row is 0 || row == Rows - 1 || column is 0 || column == Columns - 1))
                {
                    CountOutsideNeighbors(column, row);
                }

                var survives = neighbors is 3 || (neighbors is 2 && cells[index] is 1);
                nextCells[index] = survives ? (byte)1 : (byte)0;
                population += nextCells[index];
            }
        }

        (cells, nextCells) = (nextCells, cells);
        nextOutsideCells.Clear();

        foreach (var (cell, neighbors) in outsideNeighbors)
        {
            if (neighbors is 3 || (neighbors is 2 && outsideCells.Contains(cell)))
            {
                nextOutsideCells.Add(cell);
            }
        }

        (outsideCells, nextOutsideCells) = (nextOutsideCells, outsideCells);
        Generation++;
        Population = population + outsideCells.Count;

        if (stopGlidersAtEdges)
        {
            PrepareEdgeExplosions(bounds);
            LightSparks(edgeSparks, WrapEdges ? null : bounds);
            edgeSparks.Clear();
        }
    }

    private void PrepareEdgeExplosions(GridBounds bounds)
    {
        FindGlidersOnHorizontalEdge(bounds.Top, bounds);
        FindGlidersOnHorizontalEdge(bounds.Bottom, bounds);
        FindGlidersOnVerticalEdge(bounds.Left, bounds);
        FindGlidersOnVerticalEdge(bounds.Right, bounds);

        foreach (var (column, row) in OutsideLiveCells)
        {
            if (bounds.IsOnEdge(column, row))
            {
                FindGlidersAt(column, row);
            }
        }

        PrepareExplosion(edgeGliderCells, edgeSparks);
        edgeGliderCells.Clear();
    }

    private void FindGlidersOnHorizontalEdge(long row, GridBounds bounds)
    {
        if (row < 0 || row >= Rows)
        {
            return;
        }

        var lastColumn = Math.Min(Columns - 1, bounds.Right);

        for (var column = Math.Max(0, bounds.Left); column <= lastColumn; column++)
        {
            FindGlidersAt((int)column, (int)row);
        }
    }

    private void FindGlidersOnVerticalEdge(long column, GridBounds bounds)
    {
        if (column < 0 || column >= Columns)
        {
            return;
        }

        var lastRow = Math.Min(Rows - 1, bounds.Bottom);

        for (var row = Math.Max(0, bounds.Top); row <= lastRow; row++)
        {
            FindGlidersAt((int)column, (int)row);
        }
    }

    private void FindGlidersAt(int edgeColumn, int edgeRow)
    {
        if (IsAlive(edgeColumn, edgeRow) is false)
        {
            return;
        }

        for (var top = edgeRow - 2; top <= edgeRow; top++)
        {
            for (var left = edgeColumn - 2; left <= edgeColumn; left++)
            {
                var mask = ReadGliderMask(left, top);

                if (GliderPhases.Contains(mask) && HasEmptyGliderBorder(left, top))
                {
                    for (var bit = 0; bit < 9; bit++)
                    {
                        if ((mask & (1 << bit)) is not 0)
                        {
                            var column = left + bit % 3;
                            var row = top + bit / 3;
                            edgeGliderCells.Add(PatternCoordinates(column, row));
                        }
                    }
                }
            }
        }
    }

    private int ReadGliderMask(int left, int top)
    {
        var mask = 0;

        for (var bit = 0; bit < 9; bit++)
        {
            if (IsPatternCellAlive(left + bit % 3, top + bit / 3))
            {
                mask |= 1 << bit;
            }
        }

        return mask;
    }

    private bool HasEmptyGliderBorder(int left, int top)
    {
        for (var offset = -1; offset <= 3; offset++)
        {
            if (IsPatternCellAlive(left + offset, top - 1) || IsPatternCellAlive(left + offset, top + 3))
            {
                return false;
            }
        }

        for (var offset = 0; offset < 3; offset++)
        {
            if (IsPatternCellAlive(left - 1, top + offset) || IsPatternCellAlive(left + 3, top + offset))
            {
                return false;
            }
        }

        return true;
    }

    private void PrepareExplosion(HashSet<(int Column, int Row)> sourceCells, HashSet<(int Column, int Row)> sparks)
    {
        const int sparkDistance = 2;

        foreach (var (column, row) in sourceCells)
        {
            Toggle(column, row);
            ExplosionCells?.Add((column, row));
            sparks.Remove((column, row));

            foreach (var (columnOffset, rowOffset) in NeighborOffsets)
            {
                var spark = PatternCoordinates(column + columnOffset * sparkDistance, row + rowOffset * sparkDistance);

                if (sourceCells.Contains(spark) is false)
                {
                    sparks.Add(spark);
                }
            }
        }
    }

    private void LightSparks(HashSet<(int Column, int Row)> sparks, GridBounds? bounds = null)
    {
        foreach (var (column, row) in sparks)
        {
            if ((bounds is not { } edge || edge.Contains(column, row)) && IsAlive(column, row) is false)
            {
                Toggle(column, row);
                ExplosionCells?.Add((column, row));
            }
        }
    }

    private bool IsPatternCellAlive(int column, int row)
    {
        var cell = PatternCoordinates(column, row);

        return IsAlive(cell.Column, cell.Row);
    }

    private (int Column, int Row) PatternCoordinates(int column, int row)
        => WrapEdges && IsVisible(column, row) is false ? (Wrap(column, Columns), Wrap(row, Rows)) : (column, row);

    private static int Wrap(int coordinate, int length) => (coordinate % length + length) % length;

    private int CountNeighbors(int column, int row)
    {
        var neighbors = 0;

        foreach (var (columnOffset, rowOffset) in NeighborOffsets)
        {
            neighbors += IsPatternCellAlive(column + columnOffset, row + rowOffset) ? 1 : 0;
        }

        return neighbors;
    }

    private void CountOutsideNeighbors(int column, int row)
    {
        for (var rowOffset = -1; rowOffset <= 1; rowOffset++)
        {
            for (var columnOffset = -1; columnOffset <= 1; columnOffset++)
            {
                var neighbor = (Column: column + columnOffset, Row: row + rowOffset);

                if ((columnOffset is 0 && rowOffset is 0) || IsVisible(neighbor.Column, neighbor.Row))
                {
                    continue;
                }

                ref var count = ref CollectionsMarshal.GetValueRefOrAddDefault(outsideNeighbors, CellKey(neighbor.Column, neighbor.Row), out _);
                count++;
            }
        }
    }

    private bool IsVisible(int column, int row) => column >= 0 && column < Columns && row >= 0 && row < Rows;

    private static long CellKey(int column, int row) => ((long)column << 32) | (uint)row;

    internal sealed record State(byte[] Cells, long[] OutsideCells, bool WrapEdges, int Generation, int Population);

    private sealed class CoordinateComparer : IEqualityComparer<long>
    {
        public bool Equals(long first, long second) => first == second;

        public int GetHashCode(long coordinate) => unchecked((int)(coordinate >> 32) * 73856093 ^ (int)coordinate * 19349663);
    }
}

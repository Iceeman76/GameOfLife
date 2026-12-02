using GameOfLife.Simulation;
using System.Runtime.InteropServices;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace GameOfLife.Pages;

public sealed partial class Home
{
    private LifeBoard board = new(80, 48);
    private LifeBoard? initialBoard;
    private PeriodicTimer? timer;
    private string gridSize = "80x48";
    private int patternIndex = 9;
    private bool hasPreset;
    private int speed = 20;
    private bool showGrid = true;
    private bool autoGrow;
    private bool autoExplode;
    private bool showExplosionFire;
    private readonly HashSet<(int Column, int Row)> explosionCells = [];
    private bool stopGlidersAtEdges;
    private byte[] outsideCoordinates = [];
    private ElementReference boardCanvas;
    private ElementReference simulationPanel;
    private IJSInProcessObjectReference? boardModule;
    private IJSInProcessObjectReference? canvasRenderer;
    private DotNetObjectReference<Home>? canvasCallbacks;
    private string? renderingError;
    private string? fileStatus;
    private bool fileFailed;
    private string? fullscreenError;
    private int patternRequest;
    private int viewRevision;
    private int fitRevision = -1;
    private GridBounds fit;
    private (int Revision, GridBounds Bounds)? cameraBounds;
    private (int ViewRevision, int Generation) lastExplosion = (-1, -1);

    [Inject]
    private IJSRuntime JavaScript { get; init; } = default!;

    private bool IsRunning => timer is not null;
    private bool HasAdvanced => board.Generation > 0 || lastExplosion == (viewRevision, 0);
    private TimeSpan TickInterval => TimeSpan.FromSeconds(1d / speed);
    private bool IsCustomGridSize => GridSize.Presets.Any(size => size.Columns == board.Columns && size.Rows == board.Rows) is false;

    protected override void OnInitialized()
    {
        LoadPattern((patternIndex, null));
        LoadSharedPattern(new Uri(Navigation.Uri).Fragment);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (renderingError is not null)
        {
            return;
        }

        try
        {
            if (firstRender)
            {
                boardModule = await JavaScript.InvokeAsync<IJSInProcessObjectReference>("import", "./board.js");
                canvasCallbacks = DotNetObjectReference.Create(this);
                canvasRenderer = boardModule.Invoke<IJSInProcessObjectReference>("createBoard", boardCanvas, canvasCallbacks);
            }

            UpdateOutsideCoordinates();
            UpdateFit();
            var view = new { left = fit.Left, top = fit.Top, width = fit.Right - fit.Left + 1, height = fit.Bottom - fit.Top + 1 };
            var effects = new { trails = showTrails, fire = showExplosionFire, hasLiveCells = board.Population > 0 };
            var explosionCoordinates = GetExplosionCoordinates();
            canvasRenderer?.InvokeVoid("render", board.Cells, board.Columns, board.Rows, showGrid, outsideCoordinates, view, board.WrapEdges, viewRevision, effects, boardFrame, trailRevision, explosionCoordinates);
            explosionCells.Clear();

            if ((renderedPlacementVersion == placementVersion) is false)
            {
                canvasRenderer?.InvokeVoid("setPlacement", placement?.Cells, placement?.Columns ?? 0, placement?.Rows ?? 0, placementVersion);
                renderedPlacementVersion = placementVersion;
            }

            if (firstRender)
            {
                StateHasChanged();
            }
        }
        catch (JSException exception)
        {
            Console.Error.WriteLine(exception);
            Stop();
            renderingError = "The grid could not be rendered. Reload the page to try again.";
            StateHasChanged();
        }
    }

    private void UpdateOutsideCoordinates()
    {
        if ((outsideCoordinates.Length == board.OutsidePopulation * 8) is false)
        {
            outsideCoordinates = new byte[board.OutsidePopulation * 8];
        }

        var coordinates = MemoryMarshal.Cast<byte, int>(outsideCoordinates);
        var index = 0;

        foreach (var cell in board.OutsideLiveCells)
        {
            coordinates[index++] = cell.Column;
            coordinates[index++] = cell.Row;
        }
    }

    private byte[] GetExplosionCoordinates()
    {
        if (showExplosionFire is false || explosionCells.Count is 0)
        {
            return [];
        }

        var buffer = new byte[explosionCells.Count * 2 * sizeof(int)];
        var coordinates = MemoryMarshal.Cast<byte, int>(buffer);
        var index = 0;

        foreach (var (column, row) in explosionCells)
        {
            coordinates[index++] = column;
            coordinates[index++] = row;
        }

        return buffer;
    }

    private void UpdateFit()
    {
        var grow = autoGrow && board.WrapEdges is false;

        if (grow is false || (fitRevision == viewRevision) is false)
        {
            fit = new GridBounds(0, 0, board.Columns - 1, board.Rows - 1);
            fitRevision = viewRevision;
        }

        if (grow is false)
        {
            return;
        }

        const int padding = 2;
        var left = fit.Left;
        var top = fit.Top;
        var right = fit.Right;
        var bottom = fit.Bottom;
        var retainedPadding = stopGlidersAtEdges ? 0 : padding;

        foreach (var (column, row) in board.OutsideLiveCells)
        {
            if ((long)column - retainedPadding < fit.Left)
            {
                left = Math.Min(left, (long)column - padding);
            }

            if ((long)row - retainedPadding < fit.Top)
            {
                top = Math.Min(top, (long)row - padding);
            }

            if ((long)column + retainedPadding > fit.Right)
            {
                right = Math.Max(right, (long)column + padding);
            }

            if ((long)row + retainedPadding > fit.Bottom)
            {
                bottom = Math.Max(bottom, (long)row + padding);
            }
        }

        fit = new GridBounds(left, top, right, bottom);
    }

    private async Task ToggleRunningAsync()
    {
        if (IsRunning)
        {
            Stop();

            return;
        }

        if (board.Population > 0)
        {
            await RunAsync();
        }
    }

    private async Task RunAsync()
    {
        CaptureConstruction();
        using var runningTimer = new PeriodicTimer(TickInterval);
        timer = runningTimer;

        while (await runningTimer.WaitForNextTickAsync() && ReferenceEquals(timer, runningTimer))
        {
            if (TryAutoExplode() is false)
            {
                AdvanceBoard();
            }

            boardFrame++;
            RecordBoardChange();
            StateHasChanged();
        }
    }

    private void CaptureConstruction()
    {
        if (HasAdvanced is false)
        {
            RememberInitialState();
        }
    }

    private void RememberInitialState()
    {
        initialBoard = board.Copy();
        initialBoard.RestoreGeneration(0);
    }

    private void Advance()
    {
        CaptureConstruction();
        AdvanceBoard();
        TryAutoExplode();
        boardFrame++;
        RecordBoardChange();
    }

    private bool TryAutoExplode()
        => autoExplode && board.Population > 0 && (lastExplosion == (viewRevision, board.Generation)) is false && TryExplodeStillLifes();

    private void AdvanceBoard()
    {
        board.ExplosionCells = showExplosionFire ? explosionCells : null;

        if (stopGlidersAtEdges && board.WrapEdges is false)
        {
            UpdateFit();
            var edge = cameraBounds is { } camera && camera.Revision == viewRevision ? camera.Bounds : fit;
            board.Advance(stopGlidersAtEdges, edge);
        }
        else
        {
            board.Advance(stopGlidersAtEdges);
        }
    }

    private void Reset()
    {
        Stop();
        patternRequest++;

        if (HasAdvanced)
        {
            board = initialBoard!.Copy();
            gridSize = new GridSize(board.Columns, board.Rows).Value;
        }

        viewRevision++;
        ResetBoardHistory();
    }

    private void Stop()
    {
        var runningTimer = timer;
        timer = null;
        runningTimer?.Dispose();
    }

    private void UpdateSpeed()
    {
        if (timer is not null)
        {
            timer.Period = TickInterval;
        }
    }

    private async Task LoadFileAsync(InputFileChangeEventArgs change)
    {
        var request = ++patternRequest;
        Stop();
        fileStatus = null;
        fileFailed = false;

        try
        {
            await using var stream = change.File.OpenReadStream(2 * 1024 * 1024);
            using var reader = new StreamReader(stream);
            var text = await reader.ReadToEndAsync();

            if (request == patternRequest)
            {
                Stop();
                board = RleFile.Load(text);
                hasPreset = false;
                RememberInitialState();
                viewRevision++;
                ResetBoardHistory();
                gridSize = new GridSize(board.Columns, board.Rows).Value;
                fileStatus = $"Loaded {change.File.Name}. The simulation is paused.";
            }
        }
        catch (Exception exception) when (exception is FormatException or IOException)
        {
            if (request == patternRequest)
            {
                fileFailed = true;
                fileStatus = $"Could not load the file. {exception.Message}";
            }
        }
    }

    private void SaveFile()
    {
        fileFailed = false;

        try
        {
            boardModule?.InvokeVoid("downloadRle", $"game-of-life-{board.Columns}x{board.Rows}-gen-{board.Generation}.rle", RleFile.Save(board));
            fileStatus = "The RLE file is ready to save.";
        }
        catch (JSException)
        {
            fileFailed = true;
            fileStatus = "The file could not be downloaded. Try again.";
        }
    }

    private void Clear()
    {
        patternRequest++;
        Stop();
        board.Clear();
        hasPreset = false;
        RememberInitialState();
        viewRevision++;
        ResetBoardHistory();
    }

    private void ExplodeStillLifes()
    {
        CaptureConstruction();
        if (TryExplodeStillLifes())
        {
            boardFrame++;
            RecordBoardChange();
        }
    }

    private bool TryExplodeStillLifes()
    {
        board.ExplosionCells = showExplosionFire ? explosionCells : null;

        if (board.ExplodeStillLifes() is false)
        {
            return false;
        }

        lastExplosion = (viewRevision, board.Generation);

        return true;
    }

    private void Randomize()
    {
        patternRequest++;
        Stop();
        board.Randomize(Random.Shared);
        hasPreset = false;
        RememberInitialState();
        viewRevision++;
        ResetBoardHistory();
    }

    private void LoadPattern((int Index, LifeBoard? FileBoard) selection)
    {
        Stop();
        patternRequest++;
        patternIndex = selection.Index;
        hasPreset = true;
        var pattern = Pattern.Presets[patternIndex];
        fileFailed = false;
        fileStatus = null;

        if (selection.FileBoard is { } fileBoard)
        {
            board = fileBoard;
            gridSize = new GridSize(board.Columns, board.Rows).Value;

            if (pattern.AutoGrowOnLoad)
            {
                autoGrow = true;
            }

            var size = pattern.Size!;
            fileStatus = size.FitsBoard
                ? $"Loaded {pattern.Name}."
                : $"Loaded {pattern.Name} ({size.Columns} × {size.Rows}). {(autoGrow ? "Auto grow shows the entire pattern." : "Enable Auto grow to see the entire pattern.")}";
        }
        else
        {
            if (pattern.Rows[0].Length > board.Columns || pattern.Rows.Count > board.Rows)
            {
                gridSize = GridSize.Presets.First(size => size.Columns >= pattern.Rows[0].Length && size.Rows >= pattern.Rows.Count).Value;
                ResizeGrid();
            }

            board.Load(pattern);
        }

        RememberInitialState();
        viewRevision++;
        ResetBoardHistory();
    }

    private async Task ToggleFullscreenAsync()
    {
        fullscreenError = null;

        try
        {
            await boardModule!.InvokeVoidAsync("toggleFullscreen", simulationPanel);
        }
        catch (JSException)
        {
            fullscreenError = "Fullscreen could not be opened in this browser.";
        }
    }

    private void ResizeGrid()
    {
        patternRequest++;
        Stop();
        var dimensions = gridSize.Split('x');
        var resizedBoard = new LifeBoard(int.Parse(dimensions[0]), int.Parse(dimensions[1]), board.WrapEdges);
        var columnOffset = (resizedBoard.Columns - board.Columns) / 2;
        var rowOffset = (resizedBoard.Rows - board.Rows) / 2;

        foreach (var cell in board.LiveCells)
        {
            var targetColumn = cell.Column + columnOffset;
            var targetRow = cell.Row + rowOffset;

            if (board.WrapEdges is false || (targetColumn >= 0 && targetColumn < resizedBoard.Columns && targetRow >= 0 && targetRow < resizedBoard.Rows))
            {
                resizedBoard.Toggle(targetColumn, targetRow);
            }
        }

        board = resizedBoard;
        RememberInitialState();
        viewRevision++;
        ResetBoardHistory();
    }

    [JSInvokable]
    public void SetCameraBounds(int revision, long left, long top, long right, long bottom)
    {
        if (revision == viewRevision)
        {
            cameraBounds = (revision, new GridBounds(left, top, right, bottom));
        }
    }

    [JSInvokable]
    public void PaintStroke(int[] points, bool alive, int revision)
    {
        if ((revision == trailRevision) is false)
        {
            return;
        }

        var population = board.Population;

        for (var point = 0; point < points.Length; point += 4)
        {
            var startColumn = board.WrapEdges ? Math.Clamp(points[point], 0, board.Columns - 1) : points[point];
            var startRow = board.WrapEdges ? Math.Clamp(points[point + 1], 0, board.Rows - 1) : points[point + 1];
            var endColumn = board.WrapEdges ? Math.Clamp(points[point + 2], 0, board.Columns - 1) : points[point + 2];
            var endRow = board.WrapEdges ? Math.Clamp(points[point + 3], 0, board.Rows - 1) : points[point + 3];
            var steps = Math.Max(1, Math.Max(Math.Abs(endColumn - startColumn), Math.Abs(endRow - startRow)));

            for (var step = 0; step <= steps; step++)
            {
                var column = startColumn + (int)Math.Round((endColumn - startColumn) * (double)step / steps);
                var row = startRow + (int)Math.Round((endRow - startRow) * (double)step / steps);

                if (board.IsAlive(column, row) == alive)
                {
                    continue;
                }

                board.Toggle(column, row);
            }
        }

        if ((board.Population == population) is false)
        {
            RecordBoardChange();
            StateHasChanged();
        }
    }

    public void Dispose()
    {
        patternRequest++;
        Stop();

        try
        {
            canvasRenderer?.InvokeVoid("dispose");
        }
        catch (JSDisconnectedException)
        {
        }
        finally
        {
            canvasRenderer?.Dispose();
            boardModule?.Dispose();
            canvasCallbacks?.Dispose();
        }
    }
}


using System.Runtime.InteropServices;
using GameOfLife.Simulation;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace GameOfLife.Pages;

public sealed partial class Home
{
    private readonly BoardHistory history = new();
    private int boardFrame;
    private int trailRevision;
    private bool showTrails;
    private string? placementName;
    private PatternShape? placement;
    private int placementVersion;
    private int renderedPlacementVersion;

    [Inject]
    private NavigationManager Navigation { get; init; } = default!;

    private void ResetBoardHistory()
    {
        history.Reset(board);
        explosionCells.Clear();
        trailRevision++;
        CancelPlacement();
    }

    private void RecordBoardChange()
    {
        history.Add(board, lastExplosion == (viewRevision, board.Generation));

        if (IsRunning && board.Population is 0)
        {
            Stop();
        }
    }

    private void StepBack() => RestoreFrame(history.Position - 1);

    private void SeekTimeline(ChangeEventArgs args)
    {
        if (args.Value is string value && int.TryParse(value, out var position))
        {
            RestoreFrame(position);
        }
    }

    private void RestoreFrame(int position)
    {
        if (position < 0 || position > history.LastIndex || position == history.Position)
        {
            return;
        }

        Stop();
        patternRequest++;
        var exploded = history.Restore(board, position);
        lastExplosion = exploded ? (viewRevision, board.Generation) : (-1, -1);
        explosionCells.Clear();
        trailRevision++;
        CancelPlacement();
    }

    private void ArmPlacement((string Name, PatternShape Shape) selection)
    {
        placementName = selection.Name;
        placement = selection.Shape;
        placementVersion++;
    }

    private void RotatePlacement() => TransformPlacement(true);

    private void FlipPlacement() => TransformPlacement(false);

    private void TransformPlacement(bool rotate)
    {
        if (placement is { } shape)
        {
            placement = shape.Transform(rotate);
            placementVersion++;
        }
    }

    private void CancelPlacement()
    {
        if (placement is not null)
        {
            placement = null;
            placementName = null;
            placementVersion++;
        }
    }

    [JSInvokable]
    public void PlacePattern(int version, int column, int row)
    {
        if (version == placementVersion && placement is { } shape)
        {
            var coordinates = MemoryMarshal.Cast<byte, int>(shape.Cells);
            var left = (long)column - shape.Columns / 2;
            var top = (long)row - shape.Rows / 2;
            var population = board.Population;

            for (var index = 0; index < coordinates.Length; index += 2)
            {
                var targetColumn = left + coordinates[index];
                var targetRow = top + coordinates[index + 1];

                if (board.WrapEdges)
                {
                    targetColumn = (targetColumn % board.Columns + board.Columns) % board.Columns;
                    targetRow = (targetRow % board.Rows + board.Rows) % board.Rows;
                }

                if (targetColumn is >= int.MinValue and <= int.MaxValue && targetRow is >= int.MinValue and <= int.MaxValue
                    && board.IsAlive((int)targetColumn, (int)targetRow) is false)
                {
                    board.Toggle((int)targetColumn, (int)targetRow);
                }
            }

            CancelPlacement();

            if (board.Population > population)
            {
                RecordBoardChange();
            }

            StateHasChanged();
        }
    }

    [JSInvokable]
    public void CancelPatternPlacement(int version)
    {
        if (version == placementVersion)
        {
            CancelPlacement();
            StateHasChanged();
        }
    }

    private Task CopyRleAsync() => CopyAsync(false);

    private Task CopyLinkAsync() => CopyAsync(true);

    private async Task CopyAsync(bool share)
    {
        fileFailed = false;

        try
        {
            var content = share
                ? new Uri(Navigation.Uri).GetLeftPart(UriPartial.Path) + new SharedPattern(board, speed, ShareSettings()).Encode()
                : RleFile.Save(board);
            await boardModule!.InvokeVoidAsync("copyText", content);
            fileStatus = share ? "Pattern link copied." : "RLE copied.";
        }
        catch (FormatException exception)
        {
            fileFailed = true;
            fileStatus = exception.Message;
        }
        catch (JSException)
        {
            fileFailed = true;
            fileStatus = "Clipboard access failed. Use Save .rle to keep the pattern.";
        }
    }

    private SharedSettings ShareSettings()
        => (showGrid ? SharedSettings.ShowGrid : SharedSettings.None)
            | (autoGrow ? SharedSettings.AutoGrow : SharedSettings.None)
            | (autoExplode ? SharedSettings.AutoExplode : SharedSettings.None)
            | (stopGlidersAtEdges ? SharedSettings.ExplodeEdgeGliders : SharedSettings.None)
            | (showTrails ? SharedSettings.CellTrails : SharedSettings.None)
            | (showExplosionFire ? SharedSettings.ExplosionFire : SharedSettings.None);

    [JSInvokable]
    public void OpenSharedPattern(string fragment)
    {
        LoadSharedPattern(fragment);
        StateHasChanged();
    }

    private void LoadSharedPattern(string fragment)
    {
        if (fragment.StartsWith(SharedPattern.Prefix, StringComparison.Ordinal) is false)
        {
            return;
        }

        try
        {
            var shared = SharedPattern.Decode(fragment);
            Stop();
            patternRequest++;
            board = shared.Board;
            hasPreset = false;
            speed = shared.Speed;
            showGrid = shared.Settings.HasFlag(SharedSettings.ShowGrid);
            autoGrow = shared.Settings.HasFlag(SharedSettings.AutoGrow);
            autoExplode = shared.Settings.HasFlag(SharedSettings.AutoExplode);
            stopGlidersAtEdges = shared.Settings.HasFlag(SharedSettings.ExplodeEdgeGliders);
            showTrails = shared.Settings.HasFlag(SharedSettings.CellTrails);
            showExplosionFire = shared.Settings.HasFlag(SharedSettings.ExplosionFire);
            gridSize = new GridSize(board.Columns, board.Rows).Value;
            RememberInitialState();
            viewRevision++;
            ResetBoardHistory();
            fileFailed = false;
            fileStatus = "Loaded the shared pattern.";
        }
        catch (Exception exception) when (exception is FormatException or InvalidDataException)
        {
            fileFailed = true;
            fileStatus = $"Could not load the shared pattern. {exception.Message}";
        }
    }
}

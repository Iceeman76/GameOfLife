using System.Runtime.InteropServices;
using GameOfLife.Simulation;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace GameOfLife.Pages;

public sealed partial class PatternPicker
{
    private static readonly string[] Categories = Pattern.Presets.Select(pattern => pattern.Category).Distinct().ToArray();
    private ElementReference dialog;
    private ElementReference previewCanvas;
    private IJSInProcessObjectReference? module;
    private CancellationTokenSource? previewRequest;
    private int selectedIndex;
    private string search = "";
    private string category = "";
    private string? openError;
    private string? previewError;
    private LifeBoard? selectedFileBoard;
    private PatternPreview? preview;
    private PatternPreview? drawnPreview;

    [Parameter, EditorRequired]
    public int CurrentPatternIndex { get; set; }

    [Parameter, EditorRequired]
    public EventCallback<(int Index, LifeBoard? FileBoard)> OnLoad { get; set; }

    [Inject]
    private IJSRuntime JavaScript { get; init; } = default!;

    [Inject]
    private HttpClient Http { get; init; } = default!;

    private IEnumerable<IGrouping<string, (Pattern Pattern, int Index)>> FilteredPatterns => Pattern.Presets
        .Select((pattern, index) => (Pattern: pattern, Index: index))
        .Where(item => (category.Length is 0 || item.Pattern.Category == category)
            && (item.Pattern.Name.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase) || item.Pattern.Category.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)))
        .GroupBy(item => item.Pattern.Category);

    private async Task OpenAsync()
    {
        openError = null;
        search = "";
        category = "";

        try
        {
            module ??= await JavaScript.InvokeAsync<IJSInProcessObjectReference>("import", "./pattern-picker.js");
            module.InvokeVoid("open", dialog);
            await SelectAsync(CurrentPatternIndex);
        }
        catch (JSException exception)
        {
            Console.Error.WriteLine(exception);
            openError = "The pattern dialog could not be opened.";
        }
    }

    private async Task SelectAsync(int index)
    {
        previewRequest?.Cancel();
        using var request = new CancellationTokenSource();
        previewRequest = request;
        selectedIndex = index;
        selectedFileBoard = null;
        preview = null;
        drawnPreview = null;
        previewError = null;
        var pattern = Pattern.Presets[index];

        try
        {
            var fileBoard = pattern.FileName is { } fileName ? await ReadFileAsync(fileName, pattern.Size!, request.Token) : null;

            if (request.IsCancellationRequested is false)
            {
                selectedFileBoard = fileBoard;
                preview = CreatePreview(fileBoard ?? CreateInlineBoard(pattern));
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is HttpRequestException or FormatException)
        {
            if (request.IsCancellationRequested is false)
            {
                previewError = $"Could not load {pattern.Name}. {exception.Message}";
            }
        }
        finally
        {
            if (ReferenceEquals(previewRequest, request))
            {
                previewRequest = null;
            }
        }
    }

    private async Task<LifeBoard> ReadFileAsync(string fileName, GridSize size, CancellationToken cancellationToken)
    {
        var text = await Http.GetStringAsync($"patterns/{fileName}", cancellationToken);

        return RleFile.Load(text, size.FitsBoard ? size : new GridSize(512, 512));
    }

    private static LifeBoard CreateInlineBoard(Pattern pattern)
    {
        var board = new LifeBoard(pattern.Rows.Max(row => row.Length), pattern.Rows.Count);
        board.Load(pattern);

        return board;
    }

    private static PatternPreview CreatePreview(LifeBoard board)
    {
        var bytes = new byte[board.Population * 8];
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

        return board.Population is 0
            ? new PatternPreview(bytes, 0, 0, 0, 0)
            : new PatternPreview(bytes, left, top, (long)right - left + 1, (long)bottom - top + 1);
    }

    protected override void OnAfterRender(bool firstRender)
    {
        if (preview is not { } current || ReferenceEquals(drawnPreview, current))
        {
            return;
        }

        drawnPreview = current;

        try
        {
            module!.InvokeVoid("drawPreview", previewCanvas, current.Cells, current.Left, current.Top, current.Columns, current.Rows);
        }
        catch (JSException exception)
        {
            Console.Error.WriteLine(exception);
        }
    }

    private async Task LoadAsync()
    {
        if (preview is null)
        {
            return;
        }

        try
        {
            module!.InvokeVoid("close", dialog);
        }
        catch (JSException exception)
        {
            Console.Error.WriteLine(exception);
            openError = "The pattern dialog could not be closed.";

            return;
        }

        var selection = (selectedIndex, selectedFileBoard);
        preview = null;
        selectedFileBoard = null;
        await OnLoad.InvokeAsync(selection);
    }

    public void Dispose()
    {
        previewRequest?.Cancel();
        module?.Dispose();
    }

    private sealed record PatternPreview(byte[] Cells, int Left, int Top, long Columns, long Rows)
    {
        public int Population => Cells.Length / 8;
    }
}

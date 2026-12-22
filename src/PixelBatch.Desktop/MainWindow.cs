using PixelBatch;
using System.Diagnostics;
using Avalonia.Threading;

sealed class MainWindow : Window
{
    static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".tif", ".tiff", ".webp", ".bmp" };
    readonly ComboBox format = new() { ItemsSource = Options.Formats, SelectedIndex = 0 };
    readonly ComboBox compression = new() { ItemsSource = Options.Compressions, SelectedIndex = 0 };
    readonly ComboBox rotation = new() { ItemsSource = new[] { 0, 90, 180, 270 }, SelectedIndex = 0 };
    readonly NumericUpDown width = Number(0, 32000, 0);
    readonly NumericUpDown level = Number(1, 9, 6);
    readonly NumericUpDown workers = Number(1, 16, 3);
    readonly CheckBox dates = new() { Content = "Сохранить даты", IsChecked = true };
    readonly TextBlock destination = Label("Папка не выбрана", 13, .7);
    readonly TextBlock status = Label("Добавьте изображения", 13, .75);
    readonly ListBox list = new();
    readonly TextBlock dropHint = new()
    {
        Text = "Перетащите изображения или папки сюда",
        FontSize = 14, Opacity = .55, IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };
    readonly Border dropZone = new() { BorderThickness = new(2), CornerRadius = new(8), BorderBrush = Brushes.Transparent };
    readonly ProgressBar progress = new() { Height = 4 };
    readonly Dictionary<string, Result> results = new();
    string[] files = [];
    string output = "";
    Options? last;
    CancellationTokenSource? cancel;
    readonly Control settings;
    readonly Button stop;

    static NumericUpDown Number(int min, int max, int value) => new()
        { Minimum = min, Maximum = max, Value = value, Width = 108, FormatString = "0", ClipValueToMinMax = true };

    public MainWindow(string[] args)
    {
        Title = "PixelBatch";
        Width = 960; Height = 600; MinWidth = 845; MinHeight = 510;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => HighlightDrop(false));
        AddHandler(DragDrop.DropEvent, OnDrop);
        var choose = Btn("Выбрать файлы", async () =>
        {
            var picked = await StorageProvider.OpenFilePickerAsync(new() { AllowMultiple = true,
                FileTypeFilter = [new("Изображения") { Patterns = ["*.jpg","*.jpeg","*.png","*.tif","*.tiff","*.webp","*.bmp"] }] });
            if (picked.Count == 0) return;
            files = picked.Select(f => f.TryGetLocalPath()).OfType<string>().Distinct().ToArray();
            if (output == "" && files.Length > 0) SetOutput(Path.Combine(Path.GetDirectoryName(files[0])!, "PixelBatch"));
            Reset();
        });
        var header = Bar(Label(Title, 21), choose, Btn("Папка результата", async () =>
        {
            if (await Folder(this) is string dir) { SetOutput(dir); Reset(); }
        }), Btn("Сохранить", async () =>
        {
            var session = Snapshot();
            if (await StatePath(this, true) is string path) await session.Save(path);
        }), Btn("Загрузить", async () =>
        {
            if (await StatePath(this, false) is string path) Restore(await Session.Load(path));
        }), Btn("?", Help));
        format.SelectionChanged += (_, _) => Toggle();
        compression.SelectionChanged += (_, _) => Toggle();
        settings = Column(header, Bar(Label("Формат"), format, Label("Ширина · 0 = исходная"), width,
            Label("Поворот °"), rotation, dates),
            Bar(Label("TIFF"), compression, Label("Уровень Zip"), level, Label("Потоки"), workers), destination);
        stop = Btn("Остановить", () => { cancel?.Cancel(); return Task.CompletedTask; });
        stop.IsEnabled = false;
        dropZone.Child = new Grid { Children = { list, dropHint } };
        Content = Frame(settings, dropZone, Column(progress, Bar(Btn("Запустить", Run, true), stop, status)));
        KeyDown += async (_, e) => { if (e.Key == Key.F1) await Help(); };
        Closed += (_, _) => cancel?.Cancel();
        if (args.Length != 0)
        {
            files = args.Select(Path.GetFullPath).Distinct().ToArray();
            SetOutput(Path.Combine(Path.GetDirectoryName(files[0])!, "PixelBatch"));
            Reset();
        }
    }

    void HighlightDrop(bool active)
    {
        dropZone.BorderBrush = active ? new SolidColorBrush(Color.Parse("#3B82F6")) : Brushes.Transparent;
        dropZone.Background = active ? new SolidColorBrush(Color.FromArgb(20, 59, 130, 246)) : Brushes.Transparent;
    }

    void OnDragOver(object? sender, DragEventArgs e)
    {
        if (cancel == null && e.DataTransfer.Contains(DataFormat.File))
        {
            e.DragEffects = DragDropEffects.Copy;
            HighlightDrop(true);
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
            HighlightDrop(false);
        }
        e.Handled = true;
    }

    void OnDrop(object? sender, DragEventArgs e)
    {
        HighlightDrop(false);
        if (cancel != null || !e.DataTransfer.Contains(DataFormat.File)) return;
        var added = new List<string>();
        foreach (var item in e.DataTransfer.GetItems(DataFormat.File))
        {
            var path = item.TryGetFile()?.TryGetLocalPath();
            if (string.IsNullOrEmpty(path)) continue;
            if (Directory.Exists(path))
            {
                try
                {
                    added.AddRange(Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                        .Where(p => ImageExtensions.Contains(Path.GetExtension(p))));
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            else if (File.Exists(path) && ImageExtensions.Contains(Path.GetExtension(path)))
            {
                added.Add(path);
            }
        }
        if (added.Count == 0)
        {
            status.Text = "Среди перетащённых объектов нет поддерживаемых изображений";
            e.Handled = true;
            return;
        }
        files = files.Concat(added.Select(Path.GetFullPath)).Distinct().ToArray();
        if (output == "" && files.Length > 0) SetOutput(Path.Combine(Path.GetDirectoryName(files[0])!, "PixelBatch"));
        Reset();
        e.Handled = true;
    }

    Task Help() => Info(this, Title!, """
        Выберите или перетащите файлы и папки в окно. Поворот применяется перед изменением ширины.
        Для TIFF доступны Zip (Deflate), LZW и None. Для других форматов используется первая страница.
        Остановите обработку и сохраните очередь в JSON. После загрузки нажмите «Запустить». Уже готовые файлы будут пропущены.
        F1 — справка. Параметры CLI см. в PixelBatch.Cli --help.
        PixelBatch.Cli out photo.png --format tiff --level 9 --workers 2
        """);
    void Toggle()
    {
        compression.IsEnabled = format.SelectedIndex == 0;
        level.IsEnabled = compression.IsEnabled && compression.SelectedIndex == 0;
    }
    void SetOutput(string value) { destination.Text = output = value; }
    void Reset() { last = null; results.Clear(); Update(); }
    void Update()
    {
        list.ItemsSource = files.Select(f => results.TryGetValue(f, out var r) ? r.ToString() : f).ToArray();
        dropHint.IsVisible = files.Length == 0;
        progress.Value = results.Count * 100.0 / Math.Max(1, files.Length);
        status.Text = results.Count == 0 ? $"Файлов в очереди {files.Length}" : Session.Summary(results.Values);
    }
    Session Snapshot()
    {
        var o = new Options(files, output, (string)format.SelectedItem!, (int)width.Value!.Value,
            (int)rotation.SelectedItem!, (string)compression.SelectedItem!, (int)level.Value!.Value,
            dates.IsChecked == true, (int)workers.Value!.Value);
        o.Validate();
        if (o != last) Reset();
        last = o;
        return new(o, results.Values.ToArray());
    }
    void Restore(Session session)
    {
        var o = last = session.Settings;
        files = o.Files;
        SetOutput(o.Output);
        format.SelectedItem = o.Format;
        compression.SelectedItem = o.Compression;
        rotation.SelectedItem = o.Rotation;
        width.Value = o.Width;
        level.Value = o.Level;
        workers.Value = o.Workers;
        dates.IsChecked = o.KeepDate;
        results.Clear();
        foreach (var r in session.Results) results[r.Source] = r;
        Toggle();
        Update();
    }
    async Task Run()
    {
        var state = Snapshot();
        var watch = Stopwatch.StartNew();
        var batch = new Batch();
        batch.Completed += r => Dispatcher.UIThread.Invoke(() => { results[r.Source] = r; Update(); });
        cancel = new();
        settings.IsEnabled = false;
        stop.IsEnabled = true;
        try { await batch.Run(state, cancel.Token); }
        catch (OperationCanceledException) { }
        finally
        {
            settings.IsEnabled = true;
            stop.IsEnabled = false;
            Update();
            status.Text += $"   {watch.Elapsed.TotalSeconds:F2} с";
            cancel.Dispose();
            cancel = null;
        }
    }
}

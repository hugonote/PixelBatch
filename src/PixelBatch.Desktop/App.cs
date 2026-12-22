global using Avalonia;
global using Avalonia.Controls;
global using Avalonia.Layout;
global using Avalonia.Media;
global using Avalonia.Input;
global using Avalonia.Platform.Storage;
global using static Ui;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;

sealed class App : Application
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);

    public override void Initialize() => Styles.Add(new FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow(desktop.Args ?? []);
        base.OnFrameworkInitializationCompleted();
    }
}

static class Ui
{
    public static TextBlock Label(string text, double size = 14, double opacity = 1) =>
        new() { Text = text, FontSize = size, Opacity = opacity, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis };
    public static Button Btn(string title, Func<Task> click, bool accent = false)
    {
        var b = new Button { Content = title, CornerRadius = new(7), VerticalAlignment = VerticalAlignment.Center };
        if (accent) b.Classes.Add("accent");
        b.Click += async (_, _) =>
        {
            b.IsEnabled = false;
            try { await click(); }
            catch (Exception ex) { if (TopLevel.GetTopLevel(b) is Window w) await Info(w, "Ошибка", ex.Message); }
            finally { b.IsEnabled = true; }
        };
        return b;
    }
    public static StackPanel Stack(Orientation direction, params Control[] children)
    {
        var panel = new StackPanel { Orientation = direction, Spacing = 10 };
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }
    public static StackPanel Bar(params Control[] items) => Stack(Orientation.Horizontal, items);
    public static StackPanel Column(params Control[] items) => Stack(Orientation.Vertical, items);
    public static DockPanel Frame(Control header, Control body, Control footer)
    {
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        header.Margin = new(0,0,0,16);
        footer.Margin = new(0,16,0,0);
        return new DockPanel { Margin = new(22), Children = { header, footer, body } };
    }
    public static Task Info(Window owner, string title, string text) =>
        new Window { Title = title, Width = 530, Height = 290, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ScrollViewer { Margin = new(22), Content = new SelectableTextBlock {
                Text = text, TextWrapping = TextWrapping.Wrap } } }.ShowDialog(owner);

    public static async Task<string?> Folder(Window owner) =>
        (await owner.StorageProvider.OpenFolderPickerAsync(new() { AllowMultiple = false })).FirstOrDefault()?.TryGetLocalPath();

    public static async Task<string?> StatePath(Window owner, bool save)
    {
        IStorageFile? file = save
            ? await owner.StorageProvider.SaveFilePickerAsync(new() { SuggestedFileName = owner.Title + ".json", DefaultExtension = "json" })
            : (await owner.StorageProvider.OpenFilePickerAsync(new() { FileTypeFilter = [new("JSON") { Patterns = ["*.json"] }] })).FirstOrDefault();
        return file?.TryGetLocalPath();
    }
}

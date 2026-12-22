using PixelBatch;
using System.Diagnostics;

if (args.Length == 0 || args.Contains("--help"))
{
    Console.WriteLine("""
        PixelBatch <output> <files...> [--format tiff|jpg|webp|png|bmp] [--width 0..32000]
          [--rotate 0|90|180|270] [--compression Zip|LZW|None] [--level 1..9]
          [--workers 1..16] [--new-date] [--save state.json]
        PixelBatch --resume state.json [--save state.json]
        """);
    return 0;
}
try
{
    var values = new Dictionary<string, string>();
    var paths = new List<string>();
    for (int i = 0; i < args.Length; i++)
    {
        var key = args[i];
        if (!key.StartsWith("--")) paths.Add(Path.GetFullPath(key));
        else if (key == "--new-date") values.Add(key, "true");
        else if (key is "--format" or "--width" or "--rotate" or "--compression" or "--level" or "--workers" or "--save" or "--resume")
            values.Add(key, args[++i]);
        else throw new ArgumentException(key);
    }
    int Number(string key, int fallback = 0) => values.TryGetValue(key, out var s) ? int.Parse(s) : fallback;
    var state = values.TryGetValue("--resume", out var path) ? await Session.Load(path) :
        new Session(new(paths.Skip(1).ToArray(), paths.First(), values.GetValueOrDefault("--format", "tiff"),
            Number("--width"), Number("--rotate"), values.GetValueOrDefault("--compression", "Zip"),
            Number("--level", 6), !values.ContainsKey("--new-date"), Number("--workers", 3)), []);
    var batch = new Batch();
    var results = state.Results.ToDictionary(r => r.Source);
    batch.Completed += r => { lock (results) results[r.Source] = r; Console.WriteLine(r); };
    var watch = Stopwatch.StartNew();
    using var cancel = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
    try { await batch.Run(state, cancel.Token); }
    catch (OperationCanceledException) { }
    if (values.TryGetValue("--save", out var save)) await new Session(state.Settings, results.Values.ToArray()).Save(save);
    Console.WriteLine($"{Session.Summary(results.Values)}   {watch.Elapsed.TotalSeconds:F2} с");
    return cancel.IsCancellationRequested || results.Values.Any(r => r.Error != null) ? 1 : 0;
}
catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }

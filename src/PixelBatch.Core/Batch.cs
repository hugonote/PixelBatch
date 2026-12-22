using System.Diagnostics;
using System.Text.Json;

namespace PixelBatch;

public record Options(string[] Files, string Output, string Format = "tiff", int Width = 0,
    int Rotation = 0, string Compression = "Zip", int Level = 6, bool KeepDate = true, int Workers = 3)
{
    public static readonly string[] Formats = ["tiff", "jpg", "png", "webp", "bmp"];
    public static readonly string[] Compressions = ["Zip", "LZW", "None"];
    public void Validate()
    {
        if (Files.Length == 0 || string.IsNullOrWhiteSpace(Output)) throw new ArgumentException("Выберите файлы и папку результата");
        if (!Formats.Contains(Format) || !Compressions.Contains(Compression) || Level is < 1 or > 9 ||
            Rotation is not (0 or 90 or 180 or 270) || Width is < 0 or > 32000 || Workers is < 1 or > 16)
            throw new ArgumentException("Некорректные параметры обработки");
    }
}
public record Result(string Source, string Target, long Before, long After, long Ms, string? Error = null)
{
    public override string ToString() => Path.GetFileName(Source) + "    " + (Error ??
        $"{Before:N0} → {After:N0} Б    {1 - (double)After / Math.Max(1, Before):P1} экономии    {Ms} мс");
}
public record Session(Options Settings, Result[] Results)
{
    public static async Task<Session> Load(string file)
    {
        var session = JsonSerializer.Deserialize<Session>(await File.ReadAllTextAsync(file)) ?? throw new InvalidDataException();
        session.Settings.Validate();
        return session;
    }
    public Task Save(string file) => File.WriteAllTextAsync(file, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    public static string Summary(IEnumerable<Result> results)
    {
        var all = results.ToArray();
        var ok = all.Where(r => r.Error == null).ToArray();
        long before = ok.Sum(r => r.Before), after = ok.Sum(r => r.After);
        return $"Готово {ok.Length}   Ошибок {all.Length - ok.Length}   {before:N0} → {after:N0} Б" +
            (before == 0 ? "" : $"   Экономия {1 - (double)after / before:P1}");
    }
}
public class Batch
{
    public event Action<Result>? Completed;

    public async Task Run(Session session, CancellationToken token = default)
    {
        var o = session.Settings;
        o.Validate();
        Directory.CreateDirectory(o.Output);
        var done = session.Results.Where(r => r.Error == null && File.Exists(r.Target)).Select(r => r.Source).ToHashSet();
        await Parallel.ForEachAsync(o.Files.Distinct().Where(f => !done.Contains(f)),
            new ParallelOptions { MaxDegreeOfParallelism = o.Workers, CancellationToken = token }, async (file, ct) =>
        {
            var watch = Stopwatch.StartNew();
            var temp = Path.Combine(o.Output, $".{Guid.NewGuid():N}.{o.Format}");
            Result result;
            try
            {
                var info = new FileInfo(file);
                long before = info.Length;
                var modified = info.LastWriteTimeUtc;
                var created = info.CreationTimeUtc;
                await ConvertFile(info.FullName, temp, o, ct);
                if (o.KeepDate)
                {
                    if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()) File.SetCreationTimeUtc(temp, created);
                    File.SetLastWriteTimeUtc(temp, modified);
                }
                long after = new FileInfo(temp).Length;
                string target;
                for (int i = 0; ; i++)
                {
                    var suffix = i == 0 ? "" : $"-{i}";
                    target = Path.Combine(o.Output, Path.GetFileNameWithoutExtension(file) + suffix + "." + o.Format);
                    try { File.Move(temp, target); break; }
                    catch (IOException) when (File.Exists(target)) { }
                }
                result = new(file, target, before, after, watch.ElapsedMilliseconds);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                result = new(file, "", 0, 0, watch.ElapsedMilliseconds, ex.Message);
            }
            finally { File.Delete(temp); }
            Completed?.Invoke(result);
        });
    }

    static async Task ConvertFile(string file, string dest, Options o, CancellationToken ct)
    {
        var start = new ProcessStartInfo("magick") { UseShellExecute = false, RedirectStandardError = true };
        void Add(params string[] args) { foreach (var arg in args) start.ArgumentList.Add(arg); }
        Add("-limit", "thread", "1", file);
        if (o.Rotation != 0) Add("-rotate", o.Rotation.ToString());
        if (o.Width != 0) Add("-resize", $"{o.Width}x");
        if (o.Format == "tiff")
        {
            Add("-compress", o.Compression);
            if (o.Compression == "Zip") Add("-quality", (o.Level * 10).ToString());
        }
        else Add("-delete", "1--1");
        Add(dest);
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        try { await process.WaitForExitAsync(ct); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill();
            await process.WaitForExitAsync();
            throw;
        }
        if (process.ExitCode != 0) throw new InvalidOperationException((await error).Trim());
    }
}

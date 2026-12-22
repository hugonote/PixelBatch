using PixelBatch;
using System.Diagnostics;

var dir = Directory.CreateTempSubdirectory();
try
{
    string PathIn(string name) => Path.Combine(dir.FullName, name);
    string[] files = [PathIn("sample 1.png"), PathIn("sample 2.png")];
    foreach (var file in files)
    {
        using var magick = Process.Start("magick", ["-size", "200x300", "gradient:", file])!;
        await magick.WaitForExitAsync();
        if (magick.ExitCode != 0) throw new Exception("Fixture");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-1));
    }
    foreach (string format in Options.Formats)
    {
        var session = new Session(new(files, dir.FullName, format, 100, 90), []);
        var results = new System.Collections.Concurrent.ConcurrentBag<Result>();
        var batch = new Batch();
        batch.Completed += results.Add;
        await batch.Run(session);
        foreach (var result in results)
        {
            if (result.Error != null || result.Target == result.Source || result.After == 0 ||
                File.GetLastWriteTimeUtc(result.Source) != File.GetLastWriteTimeUtc(result.Target))
                throw new Exception(result.ToString());
        }
        await (session with { Results = results.ToArray() }).Save(PathIn("session.json"));
        await batch.Run(await Session.Load(PathIn("session.json")));
        if (results.Count != 2) throw new Exception("Resume");
    }
    Console.WriteLine("OK");
}
finally { dir.Delete(true); }

# Махров А. Л. 241-3211
# PixelBatch

Batch image processor built with .NET 10, Avalonia, and ImageMagick 7.

## Requirements

- ImageMagick 7 & .NET 10 SDK (`brew install dotnet@10 imagemagick` on macOS)

## Run

```sh
./run                                                                # desktop app
dotnet run --project src/PixelBatch.Cli -- out img.png --width 1200  # CLI (--help for all flags)
dotnet run --project tests/PixelBatch.Tests                          # tests
```

## Features

- Parallel batch conversion, resize, rotate, and TIFF compression (`Zip`, `LZW`, `None`)
- Preserves file timestamps; avoids overwrites with numeric suffixes
- Stop/resume jobs via JSON state (`--save` / `--resume` in CLI, `F1` help in desktop)

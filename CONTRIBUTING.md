# Contributing

Found a mistake? Open an [issue](https://github.com/RapTix1337/desktop-music-visualizer/issues). For a larger change, please open an issue first, so that we can agree on it before you put time into it.

For a pull request:

- Everything is in English: interface, code, comments and names.
- `dotnet test --filter Category!=Windows` has to be green. If you change something that can be seen or heard, please also run `dotnet test` on a computer with a screen and sound.
- For calculations (`src/MusicVisualizer.Core`), add a test that fails without your change.
- If you add or update a library, it has to be under the MIT licence, and `THIRD-PARTY-NOTICES.txt` has to name it. `build\pack.ps1` checks both. If you need one under another licence, please ask first. After changing the version of Velopack, run `python build/velopack-notices.py`.
- Your contribution is published under the [MIT licence](LICENSE) of this project.

Where things are:

| Folder | Content |
|---|---|
| `src/MusicVisualizer.Core` | calculations without Windows, fully testable |
| `src/MusicVisualizer.App` | sound, drawing, menu, updates |
| `src/MusicVisualizer.Media` | only generated code for the media controls of Windows |
| `tests/ToneProbe` | a small program that stands in for a music player |
| `build` | installer, packages for updates, list of licences |

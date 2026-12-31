# Pocket Visualizer

Music on your Windows desktop: a transparent visualizer that lies on top of everything, lets every click through, and reacts only to the sound of the one program you choose. A call or a game in the background does not make it move.

![The five styles in motion: Bars, Wave, Mirror, Ring and Dots. All but Dots also show what is playing, each in its own way, with colours from the album cover](docs/styles.webp)

- **Listens to one program**, for example your music player. The menu shows everything that makes sound right now.
- **Takes its colours from the album cover** of the song that is playing, or uses fixed colours, or your own.
- **Five styles:** Bars, Wave, Mirror, Dots and Ring.
- **Tells you what is playing**, if you want: title, artist, album and cover of the song, and how far it is.
- **Goes where you want it:** any place, any size, on any screen, and as transparent as you like.
- **Gone at the press of a key**, if you choose a hotkey, and back just as quickly.
- **Shows only while there is music** and fades away when it stops.
- **Light:** about 60 pictures per second, drawn by the graphics card.

## Download

**[Download the installer](https://github.com/RapTix1337/desktop-music-visualizer/releases/latest/download/RapTix1337.MusicVisualizer-win-Setup.exe)**, or the [portable version](https://github.com/RapTix1337/desktop-music-visualizer/releases/latest/download/RapTix1337.MusicVisualizer-win-Portable.zip) (unpack it anywhere and start `Pocket Visualizer.exe`). All versions are on the [releases page](https://github.com/RapTix1337/desktop-music-visualizer/releases). The files and the folder for settings still carry the former name, so that updates keep working.

You need Windows 11, 64-bit. Windows 10 from version 2004 on should work too, but nobody has tried it yet. Nothing else has to be installed, and you do not need administrator rights.

### Windows shows a warning

The files are not signed, because a certificate costs money. That is why Windows says "Windows protected your PC" at the first start. If you trust the file, click **More info** and then **Run anyway**.

Some Windows 11 PCs have **Smart App Control** switched on. It blocks unsigned programs completely and allows no exception for a single one, so Pocket Visualizer does not run there.

You do not have to take my word for it. Every file is built by GitHub from the code in this repository, not on my computer. From version 1.0.1 on you can check that with the [command line program of GitHub](https://cli.github.com):

```powershell
gh attestation verify "$HOME\Downloads\RapTix1337.MusicVisualizer-win-Setup.exe" --repo RapTix1337/desktop-music-visualizer
```

## How to use it

1. Start it. At the first start the menu opens; later you open it with the icon next to the clock.
2. Under **Reacts to**, choose your music player.
3. Choose a style and colours. **New** mixes your own.
4. **Move and resize** lets you drag it to its place. **Done** locks it again.
5. Under **Settings**, choose how transparent the picture is, a hotkey to hide and show it, what to show about the song, and whether the program starts with Windows.

<p align="center">
  <img width="540" src="docs/menu.png" alt="The menu, with the programs that make sound, the styles and the colours. To its left the settings, with the transparency, the hotkey, the song info and the switches">
</p>

The hotkey works whatever program is in front, and no other program gets those keys any more. That is why letters and digits need **Ctrl+Alt**, while **F1** to **F24** (without F12) also work alone. There is none until you choose one.

The colours of the album cover and the song info only work with programs that tell Windows what they are playing, as most music players and browsers do.

## Updates

New versions are fetched silently and installed at the next start, or right away with **Restart to update** in the menu. **Automatic updates** in the settings switches this off.

## Privacy

- The sound is only looked at in the moment it plays. It is never stored and never sent.
- Title, artist, album and cover of a song are only used to show them and to find the colours. They stay in memory and are never stored or sent either.
- The only connection this program makes is to GitHub, to ask for a newer version and to fetch it: a minute after the start, and then every 12 hours. As with every visit to a website, GitHub sees your IP address ([its privacy statement](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement)). With **Automatic updates** switched off, the program makes no connection at all.
- The program does not see what you type. Windows only tells it when your hotkey is pressed; other keys reach it only while one of its own windows is in front.
- There are no statistics, no accounts and no advertising.
- Your settings are in `%AppData%\MusicVisualizer`. If the program crashes, it writes the error into that folder. Windows itself may send a report about a crash to Microsoft, as with any program; you decide that in the settings of Windows.

## Uninstall

In the settings of Windows under **Apps**, like any other program. The portable version is gone when you delete its folder; switch off **Start with Windows** first. In both cases your settings in `%AppData%\MusicVisualizer` and the log of the updater in `%LocalAppData%\velopack` stay until you delete them.

## Build it yourself

You need Windows and the [.NET SDK 10](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src/MusicVisualizer.App
```

```powershell
dotnet test --filter Category!=Windows
```

`dotnet test` without the filter also runs the tests that need a screen and an output device for sound; some of them move the mouse. `build\pack.ps1 1.2.3` builds the installer, the portable version and the packages for updates, `build\pack-store.ps1 1.2.3` the package for the Microsoft Store. How to help: [CONTRIBUTING.md](CONTRIBUTING.md).

## Licence

[MIT](LICENSE), © 2026 RapTix1337. The program contains software of others, among them files of Microsoft with terms of their own: see [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

This is a private project. It is not connected with, supported or checked by Spotify, Microsoft or any other company. Spotify is a trademark of Spotify AB, Windows is a trademark of Microsoft.

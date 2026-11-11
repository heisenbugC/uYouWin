# uYouWin

uYouWin is a Windows desktop client for browsing and watching YouTube. It takes inspiration from FreeTube and uses native Windows playback and navigation, with a tab hierarchy that keeps the main sections and channel views clear.

Browse Home feeds and search, or make **My Subscriptions** your home feed to see uploads from channels in your local library. Open a channel to browse its uploads, filter videos and Shorts, view public playlists, or read public posts. Keep local playlists and watch history, sort your library, and import subscriptions, watch history, playlists, or search history from YouTube Takeout CSV files.

The player supports fullscreen, background playback while navigating, subtitles when available, seeking, and per-video quality selection. The interface is available in English, 简体中文, and 繁體中文.

## Getting started

uYouWin requires Windows 10 version 1903 or later, x64, .NET Framework 4.8, the Segoe MDL2 Assets font, and the Visual C++ x64 runtime. The bootstrapper can install the Visual C++ runtime and download .NET Framework 4.8 if needed.

Remote search and YouTube catalog features use YouTube Data API v3. In **Settings**, provide an API key and enable the API; the connection test can check the configured endpoint and key. Settings also lets you point the app at a compatible third-party Data API. API access may be subject to the provider's quota and availability. You can import library data from Takeout CSV files without setting up catalog access first.

Posts are read from YouTube's public website and are best effort; website changes can interrupt loading, and the app offers browser links as a fallback. Playback depends on formats exposed for each video and the decoders available on Windows, so requested quality may not be available on every system or stream.

## What you can do

- Browse popular categories and search results, with refresh and incremental loading.
- See uploads from saved channels on My Subscriptions; channel loading is paged and may not include every upload at once.
- Explore channel uploads, public playlists, and posts. Copy creator playlists into your editable local library as snapshots; later creator changes do not sync into those copies.
- Create and sort local playlists, view watch history, and import library records from Google Takeout CSV exports.
- Play videos in a native Windows surface, continue playback while navigating, seek, use fullscreen, choose subtitles, and select available video and audio quality.
- Use the English, Simplified Chinese, or Traditional Chinese interface.

## User data and cache

Settings, subscriptions, playlists, playback preferences, and history are stored in `%LOCALAPPDATA%\uYouWin\Data`. This is your library; back it up before reinstalling Windows or removing app data. The app keeps it across upgrades.

Disposable metadata is stored in `%LOCALAPPDATA%\uYouWin\Cache`. Cache entries expire after 30 days. You can delete the `Cache` folder to clear cached metadata; keep `Data` to preserve your library. Video and audio bytes and signed playback URLs are not cached.

## Build from source

The app targets .NET Framework 4.8 and can be built with Visual Studio 2022/MSBuild and the .NET Framework 4.8 developer tools. The full solution build expects this layout:

```text
parent-folder/
  uYouWin/                 # this repository
```

Build the application project alone from a Visual Studio Developer PowerShell:

```powershell
msbuild .\uYouWin.csproj /restore /p:Configuration=Release /p:Platform=x64
```

The application output is `bin\Release\uYouWin.exe` for this project build. To build the solution graph, including installer projects, use:

```powershell
msbuild .\uYouWin.sln /restore /p:Configuration=Debug /p:Platform=x64
msbuild .\uYouWin.sln /restore /p:Configuration=Release /p:Platform=x64
```

The solution's Release app output is `bin\x64\Release`

## Run regression checks

Regression scripts are in `Tests`. For UI presentation checks, use Windows PowerShell 5.1 in STA mode. Binary-based scripts should point at the assembly you just built; for example:

```powershell
powershell.exe -STA -File .\Tests\Run-PresentationRegression.ps1 -AssemblyPath .\bin\x64\Release\uYouWin.exe
```

Other scripts cover API paging, library features, cache behavior, playback readers and view models, viewport layout, and background playback. Some use local fixtures or mocks; live playback and clean-machine installer behavior still require manual checks. See each script's parameters and comments for its scope and prerequisites.

## Project history and license

See [CHANGELOG.md](CHANGELOG.md) for a dated summary and the full development log. uYouWin is distributed under the GNU General Public License, version 3; see [LICENSE.txt](LICENSE.txt) for the license text.

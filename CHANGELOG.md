# Changelog

This log covers the optimization sessions represented by `Plan.md`, the conversation,
and the working-tree changes since the first beta release (`ee2cfcb`, 2026-10-02).
The earlier session is reconstructed from its recorded implementation update and existing
diffs. Entries describe the resulting implementation; validation and remaining limitations
are listed separately. Existing installer and solution edits were retained, not recreated.

## Unreleased — 2026-11-11

### WinRT extension methods in Visual Studio

- Added an explicit, compile-only System.Runtime.WindowsRuntime reference using its
  existing NuGet package path. The package's injected compiler reference was omitted
  from Visual Studio's design-time reference results, hiding the AsBuffer and AsTask
  extensions even though ordinary command-line compilation could succeed. The
  reference now participates in normal assembly resolution without copying the
  reference-only DLL to app output. Playback source and behavior are unchanged.

Validation: restored packages and confirmed the bridge assembly appears in design-time
results with ReferenceSourceTarget=ResolveAssemblyReference and CopyLocal=false.
Clean Debug x64 solution rebuilds pass with VS2022 and VS18; a clean Release x64 app
rebuild passes with VS2022. Actual IDE Error List clearing was not observed.

### Transparent tabs with hierarchy-based typography

- Restyled the native WPF tabs on Home, History and Channel with transparent headers
  and content containers, without outer outlines. Primary headers use 20 DIP and
  nested channel filters use 14 DIP; page content keeps its normal 14 DIP typography.
- Selected headers have a semibold label and system-highlight underline. Retained
  native selection, wrapping headers, access keys and keyboard-only focus cues.
  Scoped shared styles preserve existing handlers and asynchronous page loading.

Validation: Debug x64 solution and Release x64 app builds pass. Full presentation,
Home subscription and channel playlist regressions pass. Compiled styles were rendered
and visually inspected with ModernWpf resources in light/dark themes and a narrow
window. Focus/access-key configuration was checked; OS keyboard input was not
simulated. The reference images were unavailable, so the appearance follows the
written requirements and exact image matching remains unverified.

### Manifest and solution build reliability

- Added execution-time recovery of the XAML Islands manifest tool and intermediate
  directory before manifest paths are calculated. It uses restored package metadata
  when temporary-build properties are missing, preserves native manifest entries,
  and reports an actionable error if the tool remains unavailable.
- Fixed solution dependencies and configuration mappings so installers consume the
  completed app and bootstrapper UI without recursively restoring/building them in
  parallel. Debug builds the app and UI; Release also builds the x64 MSI and bundle.
  Standalone packaging still prepares its prerequisites and discovers the app's actual
  output path. The MSI now includes the InfoBar attribution file.
- Updated build instructions and payload regression defaults to the current x64
  output/staging paths, with explicit overrides for other output directories.

Validation: clean parallel Debug/Release x64 solution rebuilds pass in VS2022 and
VS2026, using the matching VisualStudioVersion for each command-line toolchain.
Standalone bundle building also passes. A fault-injection harness clears manifest
properties and verifies real tool/path recovery; extracted final manifest entries
remain intact. All 39 Settings/localization checks and full presentation regressions
pass. MSI payload verification passes for all 290 files, including 139 yt-dlp runtime
files and the InfoBar license. The installer's UI was not executed.

### Settings save confirmation

- Replaced inline success text with a dismissible InfoBar at the top center of the
  Settings viewport for general, playback and display-language saves. It stays visible
  while scrolling, wraps in narrow windows, follows the selected language and closes
  on validation errors or when leaving Settings.
- The installed ModernWpf version lacks InfoBar, so added a scoped compatibility
  backport derived from upstream ModernWpf with its MIT attribution. It uses the
  existing theme, success icon and keyboard-accessible localized close button.

Validation: Debug x64 and explicit bin/Release Release builds pass. The expanded
localization/Settings suite passes 39 checks; full presentation and playback-quality
regressions pass. An isolated control rendered with installed ModernWpf theme resources
was visually inspected. Full-page theme coverage was not established by that render.

### Save creator playlists to the local library

- Added “Add to my playlists” to each creator playlist row. Saving copies all available video pages
  into an editable local playlist snapshot in source order, including repeated video occurrences;
  it does not live-sync later creator changes. A stable playlist ID prevents duplicate copies and
  leaves existing copies and local edits intact. Rows show Adding/Added states, cancel with the
  channel page lifetime, and report retryable errors without committing partial results. Browsing
  the read-only remote playlist viewer remains unchanged.

Validation: standard VS2022 Debug/Release x64 and explicit bin/Release builds pass, along with
full presentation, localization (26 checks), feature and expanded channel-playlist regressions.
Focused checks cover complete copies, order/duplicates, cancellation/error without partial writes,
idempotence/local edits, atomic duplicate inserts and compiled row-button states/navigation guards.
Normal row navigation is source-inspected; live YouTube imports and active playback were not
exercised by these focused tests.

### History and playlist sorting

- Added Sort by to History for newest first, oldest first, and title A-Z/Z-A.
  The choice applies to watch history and search history (using the search query).
- Added saved-order and name A-Z/Z-A sorting for playlists, plus saved-order,
  title A-Z/Z-A and channel A-Z/Z-A sorting for their videos. Sort controls include
  Simplified and Traditional Chinese translations and wrap in narrow playlist columns.
- Sorting preserves selection and the stored manual order. Playlist playback queues
  use the displayed video order; Move up/down are available only in Saved order.
  Playlist name sorting retains unsaved name text, and CRUD refresh keeps sort choices.

Validation: Debug x64 and explicit bin/Release Release builds pass. The full presentation
suite passes compiled-page checks for all sort modes, stable ties, selection retention,
unchanged model order, empty lists and disabled movement while sorted. Displayed queue
construction was checked in source; live playback navigation was not exercised. All
26 localization regression checks also pass.

### Takeout subscription CSV headers

- Subscription imports now exclude recognized English, Simplified Chinese and Traditional Chinese
  headers, including reordered columns and headers containing only URL and title fields. Headerless
  files retain their first channel, including channels titled “Title” or “Channel Title.”

Validation: Debug and Release x64 builds pass, and the full FeatureRegression suite passes against
both updated assemblies. Running it against the previous `bin/Release` assembly exposed the
URL/title-only header defect.

### Persistent application language

- Added English, 简体中文, and 繁體中文 choices in Settings. Selection updates application
  navigation, page actions, player controls, dialogs, and generated status text immediately
  and survives navigation and restart. Language changes retain the current page, window,
  playback service, source, position, and unsaved Settings text without recreating the player.
- Added locked targeted preference updates and atomic file replacement so saving a region
  preserves language and saving language preserves the region. Language applies after a
  successful save; failure restores the previous choice and displays a localized error.
- Preserved original video/channel metadata, user content, API data, and external diagnostics.
  Numeric CurrentCulture remains unchanged. Repeated equivalent generated text updates reuse
  their existing language binding to avoid allocating replacements on every player timer tick.

Validation: the explicit bin/Release Release build passes. The focused localization regression
passes 26 checks, including fresh-child-process persistence, live same-page Settings changes,
save-failure rollback, binding reuse, and unchanged CurrentCulture. Full presentation, quality
(38 checks), HomeSubscriptions, and FeatureRegression suites pass. The actual-window background
regression switches through zh-Hans, zh-Hant, and en during local PCM audio playback, retaining
the active service, source, page, and window while playback position advances. This does not
establish live YouTube audio behavior or translation of external content. Standard Debug/Release
x64 builds also pass at bin/x64/Debug and bin/x64/Release.

## Unreleased — 2026-11-10

### Video statistics

- Display views, likes and comments as evenly spaced icon and count pairs; unavailable counts use an em dash.
- Removed the obsolete “Dislikes unavailable” indicator from video statistics.

### Home channel navigation

- Channel names in home and search results now open their channel page. Channel and playlist
  buttons stay separate from video row double-click navigation.

### Playback bar spacing

- Increased the gap between the scrubber and controls by 8 DIP, with a 96 DIP playback bar
  height that is also restored when exiting fullscreen.

### Playlist video thumbnails

- Added bounded thumbnails beside titles in saved playlists, the bottom playback queue and the
  windowed/fullscreen video queue. Saved rows retain channel details and Add to playlist actions;
  compact queue titles wrap, with recycling virtualization and scrolling retained.
- Videos without a thumbnail URL use the existing YouTube thumbnail endpoint only for a valid
  11-character video ID. Image loading stays bounded; models, persistence and playback handlers
  remain unchanged. Uniform scaling keeps portrait thumbnails visible in full.

Validation: the explicit `bin/Release` Release build and full presentation suite pass. Manual themed
WPF checks loaded the three source row templates with a local pack image and confirmed bounded
decode widths of 280/160/160, valid-ID fallback and missing/invalid-ID handling. A full interactive
playlist/playback session was not tested. Standard Debug/Release x64 builds and `git diff --check` pass.

### Click-to-seek playback controls

- A track click seeks immediately in both the bottom playback bar and the windowed/fullscreen
  video controls. The shared scrubber receives handled preview events from the WPF slider.
- Dragging previews the target and commits the final changed position on release; a stationary
  track click does not seek twice. Thumb presses preserve their offset, lost capture clears the
  gesture, and keyboard seeking remains available through the existing playback path.

Validation: the focused ModernWpf scrubber regression passes 18 assertions, covering actual slider
class handling, immediate click seeking, release deduplication, final thumb commit, lost capture,
edge clamping and both attachment configurations. Full presentation and existing playback view-model
regressions pass, along with standard Debug/Release x64 builds and the explicit `bin/Release`
Release build after test metadata registration. `git diff --check` passes. The focused fixture uses
routed down/up events and the real cursor with the ModernWpf theme; a full OS pressed-drag stream
and live/native-video click seeking were not tested. The keyboard path is retained in code without
a new keyboard test.

### Current-video quality and loading feedback

- Added a gear popup to the windowed/fullscreen player with requested video choices
  480p/720p/1080p/1440p/2160p/Best available and audio targets 128/256 kbps. Apply to current video
  performs asynchronous replacement; opening the popup only initializes its values. Actual codec,
  dimensions and audio bitrate are shown separately from the requested preferences.
- Kept choices local to the active video, without writing global settings. New videos load saved
  defaults. Quality and audio-language changes preserve one another, and successful replacements
  retain position, paused/playing intent, volume, subtitles, queue occurrence and history through
  the existing application-owned background player.
- Kept the old source active during resolution and captured position at the native handoff.
  Disabled native AutoPlay and seek before explicit Play/Pause so paused replacement does not start
  audibly at zero. Retained optional native AV1 selection and its single available H.264 opening
  fallback. Requested audio bitrate remains subject to available AAC tracks without transcoding.
- Added cancellation and ownership checks so newer quality, fresh playback and Stop invalidate
  older replacement work. A private continuation permits the latest quality request to recover a
  canceled destructive open. Resolver failure retains the old source; destructive opening failure
  clears failed metadata and reports the error through existing async error handling.
- Added Changing quality…, Seeking…, Buffering… and Loading video… feedback independent of faded
  controls. The ring deactivates on completion, failure, Stop, detach or a hidden host; Stop clears
  loading immediately, and applying disables duplicate submissions.

Current validation: standard Debug/Release x64 and explicit `bin/Release` Release builds pass, as
does the actual-window background playback regression. Quality regressions pass 38 assertions;
the expanded view-model suite passes context preservation, cancellation/latest-request handling,
reopening after canceled native opening, fresh-play supersession, Stop and loading/gate cleanup.
The full presentation suite passes under Windows PowerShell 5.1 STA, including compiled overlay
quality controls and detach cleanup. A live 1440p AV1/AAC native probe passes decoded playback,
seeking, pause/resume and Stop after the native player changes, with 551 frames. This muted native
probe does not exercise a live quality switch through the new popup or establish audible listening
quality or compatibility with every stream/decoder. Compiled popup validation is separate; the
earlier saved-quality results below retain their original scope.

### Saved playback quality and optional native AV1

- Added optional native AV1 Main profile, 8-bit 4:2:0 support across MP4 track parsing, raw sample
  delivery and the Windows video descriptor. A bounded decoder capability query enables AV1 only
  when available. H.264 remains the compatibility path without a codec installation or added package.
- Select the highest compatible rendition within the saved preferred maximum, with Best selecting
  the highest available compatible quality. Prefer H.264 over AV1 at equal resolution/frame rate.
  If opening AV1 fails, try an available H.264 alternative once using the same audio; cancellation,
  supersession and disposal prevent retry. Later playback failures do not trigger automatic switching.
- Independently corrected portrait quality selection to use the shorter positive encoded dimension:
  1080x1920 and 1920x1080 both meet a 1080p preference. Missing width falls back to valid height;
  unavailable under-target qualities retain the lowest-compatible fallback.
- Preserved settings application to newly opened videos. Saving does not reopen or disturb the
  current video. Settings explain available codecs and nearest available AAC bitrate; Video info
  reports the codec and dimensions actually opened. Audio is neither transcoded nor increased.

For the supplied landscape video `SPfD5pGG8U0`, the actual resolver with the native capability query
selects AV1 format 400 (2560x1440) for 1440p and format 401 (3840x2160) for Best, each with the
available 129.474 kbps AAC and a 1080p H.264 compatibility resource. Its inspected inventory contains
no 256 kbps audio track, so the audio target cannot create one. H.264 alone tops out at 1080p here.

Playback verification: VS2022 standard Debug/Release and explicit `bin/Release` Release x64 builds
pass. Isolated quality/settings/fallback regressions pass 26 assertions, reader/parser checks pass
39 and playback view-model checks pass 17; existing background playback and full presentation suites
pass. Live 1440p and 2160p AV1 probes and a 1080p H.264 baseline pass decoded frames/progress,
forward seek, paused backward seek/resume and Stop. Completed paused seeks settle at the requested
target or indexed GOP start: the five-second request settled at five seconds for 1440p and 2.269
seconds for 2160p. The probe requires native Paused state, completed seeking and a position within
one second of either explicit endpoint, then resumed progress past 5.25 seconds with new frames. These
source-specific probes use the installed Windows decoder and do not guarantee all AV1 streams,
Windows machines or audio listening quality. Historical coverage limitations below retain their
original scope. The opt-in runner requires an explicit metadata file and never logs signed URLs.

### Home My Subscriptions

- Made My Subscriptions the first, selected Home tab, using actual uploads from locally saved
  subscription IDs. Trending, Music, Gaming, News, Sports and search remain available. Clearing
  search returns to My Subscriptions without issuing a second load from tab synchronization.
- Bounded each initial load, Refresh and Load more to at most five sequential channel-page
  attempts. Independent channel cursors rotate fairly; unvisited channels precede continuations,
  failures retain retryable work, and repeated/cyclic tokens exhaust their source.
- Merge loaded uploads with video-ID deduplication and publication-date descending ordering, using
  ordinal video IDs to break ties. Status reports partial coverage and loaded-channel progress:
  ordering covers loaded uploads, and Load more includes additional channels or older pages.
- Refresh rereads the saved subscription snapshot and clears prior results. Empty subscriptions
  show guidance without remote requests, and missing API credentials direct users to Settings.
  Busy guards suppress overlapping continuation clicks; canceled or superseded batches cannot
  commit video rows, cursors or stale status.

Home verification: VS2022 standard Debug/Release and explicit `bin/Release` Release x64 builds pass,
including the final explicit build after registering both new regression files. The actual Home view
model passes 16 assertions using isolated mocks for saved-ID selection, bounded/fair paging, sorted
deduplication, pending-click suppression, stale/canceled completion, refresh, retry, repeated tokens
and empty/no-key guidance. The full presentation suite passes 96 checks, including source checks for
first/default tab, private tag and blank-search routing alongside existing compiled UI/template checks;
the new tab/search events are not automated. Existing API paging and actual-window background suites
pass startup/navigation, active source/queue, Back and media-bar title checks. Scripts run with Windows
PowerShell 5.1 without live Home API calls or user-library changes. Historical manual playback, memory
and installer coverage limitations remain; earlier entries retain their original scope.

### Creator playlists and native Posts

- Added a lazy Playlists tab showing the channel creator's public, owned playlists and a separate
  read-only playlist viewer. Each Load more action requests one page. Browsing does not mutate local
  library playlists, and playback queues only the viewer's loaded videos, preserving order and
  repeated entries. Playlist-item metadata attributes videos to their actual video owner.
- Fixed queue lookup to prefer the selected object before falling back to video ID. Repeated entries
  retain their individual queue positions through Next/Previous. Explicitly opening a queue for the currently
  playing video adopts that queue without reopening media, changing pause/position or adding history;
  returning to an older page with Back preserves the active queue.
- Added native Posts from the anonymous public YouTube page and public browse continuations, with
  author/avatar, text, publication text, reported likes and the first supported image preview. Posts
  load lazily, append one page per Load more and refresh without losing current rows on failure.
  Explicit browser actions open individual posts or the full feed for polls and other attachments.
  This independent website parser uses no Data API posts endpoint, credentials or new dependencies;
  website format changes can cause visible load errors with a browser fallback.

Creator-feature verification: VS2022 standard Debug/Release and explicit `bin/Release` Release x64
builds pass. API regressions pass public creator catalog paging, nullable counts, actual video owners,
ordered repeated videos and unavailable-video filtering. The Posts service passes 24 mocked checks;
the actual-page creator-playlist/Posts fixture passes 24 assertions for lazy paging, retry/cycle/stale
guards, read-only viewer ordering and Posts refresh preservation/replacement. Playback view-model
regressions pass 17 assertions. The actual-window background suite verifies same-ID adoption at the
second repeated queue entry while retaining source, paused position and history, then confirms old-page
Back navigation preserves the newly active queue. Existing channel-filter checks pass nine assertions.
The full presentation suite passes the new UI and explicit-queue adoption checks. The explicit Release
build also passes after project registration of the new regression scripts and fixture.

A live check of the compiled native Posts service against `UCXuqSBlHAE6Xw-yeJA0Tunw` returned ten
initial posts and ten continuation posts. This scoped check does not establish compatibility with
every channel or website variant. Mocked browser checks inspect URLs without opening the user's
browser. The earlier verification below retains its original coverage and timing; manual real-stream,
memory and installer verification limitations remain unchanged.

### Comment paging and subscription cards

- Replaced the detail page's single twenty-comment request with an initial page of up to ten
  top-level comments and a bottom Load more comments action for subsequent pages of up to ten.
  Existing `GetCommentsAsync` callers retain their first-page size of twenty through a shared
  parser; the additive API returns comment IDs and continuation tokens. Replies are not paged.
- Added incremental comment rows, ID deduplication, continuation-cycle guards, retry feedback,
  and cancellation/current-video checks so stale work cannot update a different video's comments.
- Changed subscriptions to wrapping 180-pixel cards with 80-pixel avatars decoded at 160 pixels,
  an Open channel button and a bottom Unsubscribe button on each card. Unsubscribe busy guards
  and canceled/stale avatar-hydration checks prevent overlapping removal or obsolete updates.
  The ordinary WrapPanel realizes its cards; this subscription layout is not virtualized.

### Channel uploads grouped by aspect and duration

- Added All uploads, Videos and Shorts filters over one loaded collection and shared continuation
  cursor. All uploads is the initial view and retains uploads with insufficient metadata. Filtering
  loaded items makes no API request; load-more fetches one shared page with busy, cancellation,
  stale-response and duplicate/token-cycle guards and preserves rows/cursor for retry after failure.
- Applied the requested grouping: strict portrait uploads with positive duration up to 300 seconds
  are Shorts; landscape/square uploads and longer portrait uploads are Videos when metadata permits.
  This application policy does not claim YouTube's own Shorts designation. Existing batched, detail
  and popular requests fetch player embed dimensions with maxWidth=480, without extra per-video
  requests. These dimensions describe the embed aspect, not native encoded video pixel resolution.

### Verification and pending coverage

Standard Debug/Release and explicit `bin/Release` Release x64 builds pass with the current guards.
API and presentation suites pass new checks for ten-comment pages, escaped continuation tokens,
legacy twenty-comment calls and comment metadata/IDs. Classification checks cover portrait durations
299/300/301, landscape, square and unknown aspect, plus zero/overflow dimensions and nonfinite
duration. Compiled channel views have independent filters and retain unknown items under All uploads.
The presentation expectation now matches subscription avatar decoding at 160 pixels.
The dedicated actual-VideoPage fixture passes ten mocked cases covering pending double clicks,
initial/continuation retry, deduplication/idless comments, cyclic/repeated tokens, stale completion
and cancellation. The actual-ChannelPage fixture passes nine assertions using mocked API responses:
filter changes make no API calls, unknown items remain in All uploads, shared appends deduplicate,
empty filtered views retain continuation, pending requests disable the button and suppress duplicate
clicks, and canceled/stale completions leave rows/status/cursor unchanged. The existing actual-window
background-playback suite also passed after the comment/card changes, covering startup input,
playlist Save/Back and media-bar title navigation, not the new comment/card actions.

C1–C4 and S10a–S10e are complete within the stated fixture scope. These mocked UI checks do not
verify live YouTube metadata or streams; earlier deferred memory work and manual playback/installer
limitations remain as recorded below.

## Unreleased — 2026-11-09

### Launch, navigation, background playback and resizing

- Fixed a reproduced initial-window layout loop in `Views/VideoViewport.cs`. An unbounded
  Canvas measure had assigned fallback child dimensions, followed by an inactive 0×0 arrange.
  Measure now leaves explicit dimensions to Arrange, allowing layout and input to settle.
- Moved native video presentation to one persistent `PlaybackSurfaceHost` owned by MainWindow.
  Video pages acquire/release its presentation area; navigating away hides the surface while
  playback continues. Returning through Back or the media-bar title does not replace the source.
- Used the existing generic `WindowsXamlHost` to host a native UWP `MediaPlayerElement` directly.
  This bypasses Toolkit's URI-oriented `Source` converter, which is incompatible with the
  application's URI-less `MediaStreamSource`. No playback engine or package was replaced.
- Made player binding idempotent. Native detachment and host disposal occur on window shutdown,
  before the shared playback service is disposed, rather than on every page transition.
- Journal-restored video pages adopt the currently playing video and playlist instead of
  reopening the historical page's video. Explicitly opening a different video still starts it.
- Coalesced surface and overlay positioning and skipped unchanged bounds. Native sizing and
  presenter traversal now occur on changed arrangement instead of both layout passes.
- Removed obsolete MainWindow scrub handlers and their unused state; the shared scrubber
  remains responsible for pointer and drag interaction.

### Idle memory and resource lifetime

- Replaced whole-stream background fragment indexing with demand-driven indexing approximately
  30 seconds ahead of reads or seeks. The scanner waits without further network work once it
  has met demand, including while paused, and wakes for a seek or disposal.
- Preserved indexed history for backward seeking. Bounds are fragment-granular; a distant seek
  still needs to index intervening fragments before reaching the requested position.
- Removed page-owned native islands from retained navigation pages. Stopped page timers,
  canceled metadata requests, and detached overlay/layout handlers when their views unload.

### Subscriptions and history

- Added channel avatars to subscription rows, with bounded decoding, a placeholder, recycling
  virtualization, and readable channel names.
- Displayed stored subscriptions immediately, then sequentially recovered missing avatars from
  cached channel metadata or the configured API. Refresh/unload cancels work, stale completions
  cannot update the list, selection is preserved, and authentication/quota failures stop fetching.
  Avatar recovery does not rewrite the subscription library.
- Added bounded video thumbnails to watch-history rows while preserving title, channel, date,
  playlist actions and double-click navigation.
- Added a view-only thumbnail URL fallback for imported history entries with valid 11-character
  YouTube IDs. Existing URLs remain intact; invalid IDs retain a placeholder. This does not
  rewrite history or require an extra metadata request.

## Unreleased — 2026-11-07 optimization session

### Browsing, metadata and presentation

- Added Home category tabs for Trending, Music, Gaming, News and Sports. Category requests and
  continuation pages retain the selected region and category; search paging remains independent.
- Added a category-aware popular-video API overload while preserving existing service signatures.
- Added cancellation ownership and generation checks to Home loads. Superseded successes,
  failures and finally blocks cannot replace current results/status; canceled continuation
  requests retain their token. Result IDs are deduplicated with ordinal comparison.
- Added loading/error feedback, category-preserving refresh, and search/category selection
  synchronization. Revisited pages refresh the active search/feed after canceled work.
- Replaced eager Home wrap-layout realization with recycling result rows and responsive search
  sizing. Channel uploads also explicitly use recycling virtualization.
- Fetched and parsed nullable video view/like/comment counts for detail, popular and enriched
  search results. Missing counts remain distinct from reported zero. Dislikes are unavailable
  without the required owner authorization and are not estimated or fabricated.
- Fetched optional channel banners through `brandingSettings`, retaining existing avatars and
  public channel metadata. Channel loading and subscription actions reject stale completions.
- Condensed video details, added publication date/duration/public counts, expandable descriptions,
  channel avatars, comment-author avatars and dates, and independent cancellable metadata loads.
- Refreshed details after playlist navigation and prevented old detail requests from overwriting
  the newly selected video. Loading animation stops when the page unloads.
- Added `BoundedImageConverter` and its project entry. Missing/invalid image URLs no longer throw
  during item-template initialization, and thumbnail/avatar decoding is limited to display needs.
- Used a ModernWpf ToggleSwitch for the API-enabled preference with its existing load/save
  behavior. Custom playlist buttons now resolve the themed Button style. Theme backgrounds and
  optional-banner initial visibility were corrected.

### Playback correctness and performance

- Serialized video/audio replacement opens in the playback view model. The newest queued video
  request wins; Stop invalidates queued work; superseded operations cancel quietly. Audio changes
  cannot restore a previous video while a different video is opening.
- Kept current video/playlist metadata consistent after failed replacements and prevented obsolete
  completions from publishing state/history.
- Extended media-source factory cleanup to failures in every initialization stage, including
  descriptor creation after readers have begun scanning.
- Replaced per-byte H.264 conversion and its temporary list with a validated two-pass conversion
  into one exact output array. Preserved SPS/PPS insertion and output bytes; validated 1-, 2- and
  4-byte NALU lengths and rejected malformed/truncated/overflowing lengths.

### Team workflow and documentation

- Read and applied `AGENTS.md`; initialized Planner, Architect-Senior, Feature-Developer,
  UI-Styler and Junior-Assistant roles with their specified models and task boundaries.
- Expanded `Plan.md` with dependency mapping, exact contracts, tagged atomic tasks and the
  subsequent user-reported navigation, memory, resize and startup regressions.
- Updated README with browsing/playback behavior, reproducible checks, memory-experiment scope,
  and the explicit VS2022 Release x64 output command. VS18's legacy NuGet resolution issue was
  diagnosed without changing dependency versions.

## Earlier recorded session — 2026-10-29

### Playback and streaming stability

- Serialized sample reads and seeks per track and stream-start requests. Sought video once to
  a keyframe, then aligned audio to that actual start.
- Coordinated scan-progress conditions/signals to avoid missed wakeups; disposed cancellation
  registrations after each wait.
- Advanced sample cursors only after successful reads, marked keyframes/discontinuities for
  Media Foundation, and handled reordered presentation timestamps during keyframe lookup.
- Queued only the latest position during a native seek and displayed the requested position
  and seeking feedback in the overlay and bottom bar.
- Released active sources/readers on Stop, cleaned canceled/failed opens, and published source
  metadata after successful opening. Stop-related cancellation does not open an error dialog.
- Canceled/disposed page detail requests on unload and removed synchronous network-scanner
  waits from disposal on navigation/Stop.
- Bounded HTTP response-body reads before buffering, validated range/status/size behavior,
  and applied cancellation/timeouts while reading response bodies. Servers ignoring Range
  no longer cause an entire large response to be buffered before rejection.

### Build and installer edits present at continuation

- Added Debug/Release x64 application configurations with C# 7.3 and updated solution platform
  mappings. Added `AGENTS.md` and `Plan.md` to solution-visible project items.
- Changed installer build chaining to MSBuild tasks, adjusted x64 MSI paths, marked harvested
  payload components as Win64, and selected the local VC++ x64 redistributable payload.
- Retained the existing redistributable and installer modifications. The current optimization
  work has not rebuilt or installed the complete MSI/bootstrapper chain.

## Regression coverage and measurements

- Added or extended API paging, feature, cache, presentation, native-surface, playback-reader and
  playback-view-model regressions. Binary-based tests use an explicit/current Release assembly
  instead of silently loading older Debug binaries.
- Added `Run-ViewportLayoutRegression.ps1`: the previous binary fails the zero-size/unbounded
  layout case; the corrected binary passes convergence, resize and input-dispatch checks.
- Added `Run-BackgroundPlaybackRegression.ps1` and its C# fixture. Silent local PCM drives a real
  URI-less media source and production host. Coverage includes hide/show, resize, pause/resume,
  actual playlist Save/Back and repeated actual media-bar title handlers, source identity,
  absence of unexpected closure/failure, and continued playback position. Fixture library data
  is isolated; no YouTube credentials or network calls are used.
- Added finite fragment fixtures verifying idle indexing plateaus, wakes for a forward seek,
  plateaus again, supports backward seeks and exits on cancellation, plus repeated-seek and
  malformed-AVC cases.
- Verified actual-window startup navigation, Home and History tab selection, history scrolling,
  cached subscription-avatar hydration without library writes, and explicit Stop. Recorded short
  idle/playing/paused/stopped memory counters; these do not establish long-term leak freedom.
- Added repeatable memory probes. In the 2,000-frame 128 KiB AVC workload, managed allocations
  fell from 526,376,064 to 262,296,192 bytes (about 50%). This measures allocation churn, not a
  percentage reduction of the whole application's RAM use.
- In a separate synthetic WPF workload of 200 independently decoded local images, eager layout
  realized 200 rows versus 7 with virtualization. Source-size/eager private-memory delta was
  266,870,784 bytes; bounded/virtualized delta was 76,554,240 bytes. Native image buffers explain
  why managed-heap deltas were much smaller. These are scenario results, not a full-app profile.
- Native source-less bounds/Uniform-resize checks and offscreen light/dark rendering were used
  alongside the active-source checks. Temporary probe processes are hidden and time-limited,
  with cleanup restricted to verified fixture directories.

### Validation limits

The synthetic/native PCM checks exercise the reported navigation handlers but do not replace
real YouTube H.264/AAC, multi-monitor/fullscreen, long idle soak, or clean-machine installer
testing. Native decoder memory and navigation-journal retention have not been ranked in a
complete application profile. Unknown-duration/live-stream policy remains unchanged.

### Latest verification — 2026-11-09

Debug and Release x64 compilation completed without warnings, including the standard Visual Studio
output folders and the explicit Release folder used by the fixtures. API paging, feature/library, disk cache,
presentation, reader/seek, playback-view-model, viewport convergence, native surface, and active
application-background-playback regressions all passed against the current source/Release binary.
The compiled presentation checks cover null/local images and valid/invalid/preserved history URLs.
The earlier memory experiments passed with the scope stated above. Installer and live YouTube
H.264/AAC/multi-monitor/long-soak checks remain outside this automated validation.

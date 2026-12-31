# skeleton

this is so stupid.

## Usage
```html
<script type="module" src="https://skeleton.minji.love/skeleton.min.js" data-fps="40" data-size="25" data-z="9999"></script>
```

## OBS

Add a Browser Source pointing at `https://skeleton.minji.love/obs/` w/ resolution set to your output res for random skeletons. Query params (`?size=30&fps=40&chance=0.01`)

For skeletons only when you trigger them, use `https://skeleton.minji.love/obs/redeem.html` with the native overlay below.

### Native Windows overlay

Download `skeleton.exe` from [Releases](https://github.com/patttterson/skeleton/releases) (needs the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0); Windows will prompt if it's missing) and run:

```bash
skeleton.exe "https://skeleton.minji.love/obs/redeem.html?size=30&fps=40"
```

It runs a skeleton whenever something on your PC requests `http://127.0.0.1:4477/run`, on your monitor and in every OBS Browser Source pointing at `redeem.html` (needs OBS's WebSocket server on, under Tools → WebSocket Server Settings).

Stream Deck: while `skeleton.exe` is running, add a System → Website action with `http://127.0.0.1:4477/run` and tick "GET request in background".

Channel points: use a bot that sees your redemptions, like [Streamer.bot](https://streamer.bot), and have it request the same address when the reward is redeemed. Add `?name=` and their username (URL-encoded) to show it above the skeleton in OBS. The skeleton itself never connects to Twitch.

Open with OBS: download `skeleton.lua` from the same release, add it in OBS under Tools → Scripts, set the exe path and URL, then reload the script. It starts the app in the background with OBS and closes it when OBS exits.

Sound: it plays a random footstep each time a foot lands, panned to where the skeleton is. `&volume=0.5` sets the volume (0 to 1). To use your own, put 16-bit `.wav` files in a `sounds` folder next to `skeleton.exe`, or replace the ones in `native/sounds` and rebuild. To hear it on stream, add an Application Audio Capture source in OBS and pick `[skeleton.exe]: skeleton`.

To build: `dotnet publish native -c Release -o out`

## Build
```bash
bun build skeleton.js --minify --outfile skeleton.min.js
```
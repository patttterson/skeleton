# skeleton

this is so stupid.

## Usage
```html
<script type="module" src="https://skeleton.minji.love/skeleton.min.js" data-fps="40" data-size="25" data-z="9999"></script>
```

## OBS

Add a Browser Source pointing at `https://skeleton.minji.love/obs/` w/ resolution set to your output res for random skeletons. Query params (`?size=30&fps=40&chance=0.01`)

### Channel point redemptions (must self host!)

1. Create an app at https://dev.twitch.tv/console/apps. Client type Confidential, OAuth redirect URL `[whatever your domain is]/twitch/callback`.
2. Cloudflare Pages:
   - create a KV namespace and bind it as `TWITCH_KV` (Settings → Bindings)
   - add variables: `TWITCH_CLIENT_ID`, `TWITCH_BROADCASTER` (your Twitch login name)
   - add secrets: `TWITCH_CLIENT_SECRET`, `SKELETON_KEY` (any long random password)
   - redeploy
3. Visit `[domain]/twitch/login` and approve. Only `TWITCH_BROADCASTER` can connect.
4. OBS Browser Source: `[domain]/obs/redeem.html?key=SKELETON_KEY&reward=Summon Skeleton` (`reward` is the reward title or ID, if left out will run on every redemption)

### Native Windows overlay

Download `skeleton.exe` from [Releases](https://github.com/patttterson/skeleton/releases) (needs the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0); Windows will prompt if it's missing) and run:

```bash
skeleton.exe "[domain]/obs/redeem.html?key=SKELETON_KEY&reward=Summon Skeleton"
```

Stream Deck: while `skeleton.exe` is running, add a System → Website action with `http://127.0.0.1:4477/run` and tick "GET request in background". It runs on your monitor and on stream (needs OBS's WebSocket server on, under Tools → WebSocket Server Settings).

Open with OBS: download `skeleton.lua` from the same release, add it in OBS under Tools → Scripts, set the exe path and URL, then reload the script. It starts the app in the background with OBS and closes it when OBS exits.

Sound: it plays a random footstep each time a foot lands, panned to where the skeleton is. `&volume=0.5` sets the volume (0 to 1). To use your own, put 16-bit `.wav` files in a `sounds` folder next to `skeleton.exe`, or replace the ones in `native/sounds` and rebuild. To hear it on stream, add an Application Audio Capture source in OBS and pick `[skeleton.exe]: skeleton`.

To build: `dotnet publish native -c Release -o out`

If the page ever logs `login revoked` (password change, app disconnected), visit `/twitch/login` again.

## Build
```bash
bun build skeleton.js --minify --outfile skeleton.min.js
```
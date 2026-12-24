# Phone remote protocol, v1

Any app can control ToastiMedia with this HTTP API. The built-in page at `/` uses nothing else, so it doubles as a reference client.

The server listens on port 8321 by default, only while Phone remote is on.

## Pairing

`POST /api/v1/pair` with `{"pin":"123456"}` returns `{"token":"…"}`. Five wrong codes lock pairing for a minute. The QR code opens `/#k=TOKEN` directly.

Send the token as an `X-Token` header on every other call. "Unlink all phones" replaces it.

## Calls

| Call | Result |
|---|---|
| `GET /api/v1/state` | Current state as JSON |
| `GET /api/v1/events` | The same JSON as server-sent events, when it changes, at most twice a second |
| `GET /api/v1/list` | `{"from":0,"items":["title"]}`, up to 500 titles around the current one |
| `POST /api/v1/cmd` | `{"cmd":"…","value":…}` |

Commands without a value: `toggle`, `prev`, `next`, `back`, `forward`, `mute`, `fullscreen`, `shuffle`, `loop`, `stop`.
With a value: `seek` (seconds), `volume` (percent), `play` (playlist index), `sid` and `aid` (track id as text, `"no"` turns subtitles off).

No command accepts a path or link, so a paired phone can only play what's already in the playlist.

## Limits

Traffic is plain HTTP, so anyone able to read the Wi-Fi could read the token. Use it on networks you trust.

## Where this can go

- **Native phone app:** pair by QR, then use `/events` and `/cmd`. Read `v` in the state and ignore unknown fields.
- **Watch on the phone:** add `GET /api/v1/media/{index}` with Range support, limited to playlist items.
- **Send from the phone:** add an `open` command for http and https links, confirmed on the PC.
- **Away from home:** use a private network such as Tailscale. Do not forward the port.

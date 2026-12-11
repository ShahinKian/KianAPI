# SRT ingest integration gate

The live ingest engine supports RTMP and SRT through the same private MediaMTX HTTP authentication callback. SRT carries the action, canonical tenant/channel/source path and publisher credentials in its stream ID; never put a reusable production key in shell history, tickets or logs.

## Encoder URL formats

Custom MediaMTX syntax:

    srt://HOST:8890?streamid=publish:live/TENANT_GUID/CHANNEL_GUID/SOURCE_GUID:publisher:STREAM_KEY&pkt_size=1316

Standard SRT stream-id syntax:

    srt://HOST:8890?streamid=%23!::m=publish,r=live/TENANT_GUID/CHANNEL_GUID/SOURCE_GUID,u=publisher,s=STREAM_KEY&pkt_size=1316

The API issues a 256-bit stream key once. The engine callback validates it against the tenant/channel/source credential digest and enforces the fixed publisher lease deadline. Do not assume that a SQL heartbeat renews an already-authenticated MediaMTX connection; the encoder must reconnect and reauthorize when its session expires. SRT transport encryption and network protection must be configured separately for deployments that require confidentiality on untrusted networks.

## CI coverage

- Real pinned MediaMTX SRT listener and FFmpeg/libsrt publisher.
- Invalid SRT credential rejection at the HTTP auth callback.
- Both custom and standard stream-id parsing.
- expireAt closes an active publisher within the expected bounded window.
- Supervised SRT publisher revocation is observed by the watchdog and reported only after the connection disappears from the engine inventory.

This is an isolated protocol integration gate, not a complete API + SQL + tenant credential issuance end-to-end test. Keep public ingest disabled until the separate SQL/API callback, network, TLS, resource and failover readiness gates pass.

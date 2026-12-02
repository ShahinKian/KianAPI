# Playback session and HLS checkpoint

Apply database/library/002_playback.sql and database/media/002_variants.sql after the corresponding 001 scripts, before enabling these modules. These are one-time SQL upgrades; do not run against production without backups and validation.

Enable MediaWorker:Enabled and MediaWorker:HlsEnabled only on the restricted media worker host with ffprobe and ffmpeg available. HLS uses single rendition, maximum 720p, not adaptive bitrate. The input limit remains 20 MiB. Object storage must be private and its signed URLs must be reachable by the player. Use exact trusted CORS origins.

Player flow:
1. POST /api/v1/tenants/{tenant}/playback/centers/{center}/contents/{content}/sessions.
2. GET /api/v1/tenants/{tenant}/media-assets/{asset}/hls?sessionId={id}, or /read-url?sessionId={id}.
3. PUT /api/v1/tenants/{tenant}/playback/sessions/{id}/progress with {"positionSeconds":10} every 10 seconds. Session expires after 2 minutes without progress. Continuous playback clock disallows seeking for now.
4. GET advertising/centers/{center}/break-plan?contentId={content}.
5. POST advertising/centers/{center}/decision with sessionId, contentId, breakKey, placement, mediaKind.
6. DELETE playback/sessions/{id}.

The session limit is three per user per tenant, not a hard limit on already signed URL usage. HLS URLs remain valid for 15 minutes; refresh the manifest before expiration. Read URL is valid for 2 minutes. Original media read-url now requires a playback session, so image delivery needs a separate authorized endpoint. One ad per break only; banner, overlay and live decisions are not yet enabled. Ad events are not billable proof. No public playback or audience membership implemented. No deployment or runtime tests implied.

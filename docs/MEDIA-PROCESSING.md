# Media processing configuration and compatibility

Apply database/media/003_multipart.sql and 004_probe_metadata.sql after the initial media schema and 002_variants.sql. The adaptive HLS and preview implementation requires no additional schema. No production migration is performed by these commits.

Configuration:
- MediaWorker:Enabled: true on a designated processor instance.
- MediaWorker:HlsEnabled: true to generate HLS.
- MediaWorker:MaxVideoHeight: 360..1080 (global cap, not a subscription entitlement).
- MediaWorker:EncodeTimeoutMinutes: 15..720 per rendition, default 120.
- MediaWorker:PreviewsEnabled: true for optional JPEG thumbnails and PNG audio waveforms.
- MediaWorker:InputDirectory: dedicated input workspace (default OS temp).
- MediaWorker:DownloadTimeoutMinutes: 5..240, default 60.

Install ffmpeg with libx264/AAC and ffprobe on the worker. Use an isolated non-root processing environment with CPU, memory, disk, network and process limits. The input disk check is only an advisory free-space check, not a quota or concurrent reservation. HLS output still uses OS temp. The worker currently uses the API host process and must be separated before production scaling.

Video rendition profiles are bounded by source dimensions and a configured global cap; current implementation uses coded dimensions, no autorotation, and assumes square output pixels. Rotation and anamorphic source normalization need further tests. Segment duration targets six seconds; frame-level alignment and peak bandwidth measurements require playback testing. Audio keeps its previous single playlist. Existing HLS assets are not re-encoded automatically.

GET /api/v1/tenants/{tenant}/media-assets/{asset}/hls?sessionId=... returns a master or legacy media playlist. Nested playlists use relative query URLs and require the same bearer authentication. Players must attach bearer authentication to API playlist requests (not storage requests). S3 segment links currently expire after 15 minutes; long playback requires manifest refresh or a dedicated media delivery authorization layer. No CDN/DRM guarantee.

GET /api/v1/tenants/{tenant}/media-assets/{asset}/preview/{kind} (thumbnail or waveform) returns a two-minute signed URL for eligible tenant users. Preview generation is optional and best-effort. PNG waveform is not numeric waveform data.

Remaining: bounded retry and dead-letter workflow, duplicate processing protection, orphan reconciliation, multipart expiration worker and storage lifecycle, usage quota reservation, independent worker deployment, real object storage/FFmpeg and browser playback integration tests.

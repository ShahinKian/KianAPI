# Versioned media processing

Apply database/media/011_variant_versions.sql after prior media scripts. Drain old API and worker instances before deployment. The migration replaces the original unnamed unique constraint with a filtered unique index for active variants. Existing variants remain active.

POST /api/v1/tenants/{tenant}/media-jobs/{asset}/reprocess with maxHeight (null,360,480,720,1080) and current rowVersion requests replacement HLS without changing Ready status. The worker must have HLS enabled. The configured worker maximum remains a hard cap. GET /api/v1/tenants/{tenant}/media-jobs/{asset}/versions lists version history.

A fresh storage prefix is used for every output. Old HLS versions are retired transactionally only when the replacement is registered. Nested master playlist URLs include a version identifier; requests still require a matching active playback session and current rights/watermark checks. Existing versions are not deleted automatically. Old clients refreshing a single media playlist without a version can switch to the new active version. A policy change can block older watermarks even during processing.

Storage accounting includes retained variants. Each new processing attempt reserves additional capacity; previous failed-attempt reservations remain conservatively charged until reconciliation. The worker output budget excludes prior reservations. No automatic reclamation of retired variants or orphan reservations yet. Full runtime concurrency, SQL migration, playback switching and FFmpeg tests remain mandatory. No production migration or media processing was executed.

Next: image/logo watermark, storage location registry and routing, archival policies, DRM integration and safe automated deletion.

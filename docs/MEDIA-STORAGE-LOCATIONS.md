# Storage location registry foundation

Apply scripts 012_logo_watermark.sql and 013_storage_locations.sql after previous media scripts. Existing and new assets and variants initially use the primary storage code. The primary row represents the existing S3 bucket; no objects are moved. CapacityBytes=0 represents unspecified capacity, not a hard quota. GET /api/v1/media-storage/locations provides platform-admin logical capacity and usage reporting.

This checkpoint deliberately does not enable alternative storage destinations: the existing S3 services still use the configured primary endpoint. Before allowing non-primary codes, refactor all read/write, multipart, HLS, logo, preview, inventory and cleanup operations to resolve a location-specific client and bucket, enforce admission reservations, and persist the upload destination. Do not manually change asset or variant location codes. Credentials must remain in server-side secret configuration. No automatic migration or failover is implemented.

Logo watermark accepts logoAssetId and logoWidthPercent in the existing watermark policy endpoint. The logo must be a validated tenant image, up to 5 MiB and 4096 pixels per dimension. Worker overlays the image on HLS renditions with the configured opacity and position. Logo and text can overlap if both are enabled; layout refinement and actual FFmpeg rendering tests remain necessary. Existing videos require reprocessing when the watermark revision changes.

No database script or production storage operation was executed.

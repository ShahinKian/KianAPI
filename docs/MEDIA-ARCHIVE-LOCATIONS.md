# Online archive storage lifecycle

Apply 025_archive_locations.sql. PlatformAdmin storage location configuration now supports isArchive. Archive locations are excluded from normal upload placement. Primary cannot be archive. Existing media locations cannot change class while occupied.

Use the existing relocation reserve endpoint with purpose=Archive, destinationCode=<archive location>, autoCopy=true. The original must meet tenant age retention, its library content must be Archived, and no active asset playback sessions may exist. Worker copies and verifies SHA256. Administrator promotion rechecks archive status and active sessions. Source is retained until existing reconciliation completes. Restore uses purpose=Restore to a nonarchive location with the same copy and promotion workflow. Finish source reconciliation before starting a reverse relocation. No automatic publication on restore.

This is online S3-compatible archive storage, not AWS Glacier or other offline retrieval tiers. HLS/preview objects remain at their original locations. Library status can change in a separate database, so exclusive maintenance remains mandatory. Archive locations must remain online and accessible for reads and processing. No physical migration, source deletion or runtime test was performed.

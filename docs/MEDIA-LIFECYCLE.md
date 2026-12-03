# Media lifecycle maintenance checkpoint

Apply 008_quarantine.sql. Quarantine is a logical journal with a seven-day hold, ETag and size snapshot and explicit release. It does not move or delete objects.

The API intentionally has no physical DELETE operation. An administrator must first stop all writers (API, workers, ingest, external storage clients), wait for signed URLs to expire, verify all application and external references, verify retention/versioning/object lock and take a backup. Only then may a storage administrator perform a reviewed deletion using their storage tooling. Never treat a LIST or HEAD alone as proof that all physical versions are gone. AWS and compatible systems can retain noncurrent versions or incomplete multipart parts. This maintenance procedure is not automated.

MediaMaintenance:ReconciliationEnabled defaults false. Enable only in an exclusive maintenance deployment with storage writers disabled and a verified unversioned bucket without retained versions or pending multipart sessions. The confirm-absence endpoint closes an orphan hold after seven days, after reference checks and a HEAD 404. The reconcile-deletion endpoint is restricted to old Rejected assets without variants, covers, multipart sessions or active content. It checks all configured module databases and verifies the entire asset prefix is absent before marking Deleted and releasing original and reserved capacity. A tombstone is retained. The API cannot prove external references or bucket physical deletion; the maintenance prerequisites remain essential. No production deletion or SQL migration was executed.

Heartbeat is renewed every 45 seconds with a five-minute lease; final writes check lease ownership under a serializable transaction. Job duration remains capped at six hours. Old workers must be drained before deploying. Broker acknowledgement timeout and duplicate/stale worker object cleanup still require integration tests.

Remaining: automated cross-module deletion orchestration, versioned storage reconciliation, multi-audio/subtitles, rotation and aspect normalization, watermark, DRM, multi-storage, archival policies, variant versioning and operational tests.

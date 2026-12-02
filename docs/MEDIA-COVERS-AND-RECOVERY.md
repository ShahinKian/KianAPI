# Media covers and recovery checkpoint

Apply database/media/005_covers.sql then 006_processing.sql after prior media scripts. No production migration is executed automatically.

Upload user artwork with the existing small-file media endpoint and wait for Ready status. PUT /api/v1/tenants/{tenant}/media-assets/contents/{content}/cover with assetId and rowVersion (null for first assignment). GET returns source Custom, Waveform, Thumbnail or Default. Clear a cover with null assetId and the current rowVersion. Custom artwork is preferred; generation of optional fallbacks still occurs independently so clearing artwork can reveal a fallback. Default is rendered by the frontend. Existing legacy cover fields are not imported automatically. Artwork assignment may change for non-archived content; new uploads currently require Draft.

Media processing uses SQL leases, three total attempts, six-hour job timeout and seven-hour lease expiry. Terminal failures are persisted as Failed. This is not a broker dead-letter queue. Outer broker/network failures can still be requeued, and invalid envelopes need further poison-message handling. Lease expiry is deliberately conservative; recovery may take hours after a crash. Test broker consumer acknowledgement timeouts for long jobs. No automated retry endpoint yet.

MediaWorker:CleanupEnabled enables a sweep every five minutes for expired multipart sessions, after a ten-minute grace period. Uncompleted uploads are aborted and marked Rejected. Completed objects are preserved for explicit recovery. Configure bucket AbortIncompleteMultipartUpload lifecycle as a second line of defense. Orphan objects and completed-but-uncommitted uploads still need reconciliation.

Remaining: independent worker, durable dead-letter/retry administration, quota reservations, broker timeout configuration, production tests and resource isolation. AI remains last.

# Read-only media inventory and derivative reservations

Apply database/media/007_derivative_reservations.sql before deploying the new binary. Enable MediaQuota__Enforce consistently on API and worker processes; the independent worker needs the Commercial connection string when enforcement is enabled.

The worker reserves an estimated derivative budget before encoding, based on actual probe duration, configured renditions and a 25% margin. HLS uploads cannot exceed the reserved HLS budget. Preview output is bounded at 5 MiB. The reservation is replaced with registered variant usage on successful SQL commit. Failed attempts retain their reservation; retry may reuse it. This is intentionally conservative but does not account for all orphaned bytes from previous attempts. Quota enforcement remains opt-in.

Expired multipart sessions with a completed object of the expected size and canonical key are recovered into Uploaded and an outbox event is written transactionally. Mismatched objects are retained and rejected. The processor still validates media before Ready; recovery is not publication.

Platform admin read-only endpoints under /api/v1/tenants/{tenant}/media-inventory:
- objects?continuation=... lists up to 500 objects under the tenant asset prefix, classifying originals, size mismatches, registered variant prefixes, in-flight objects and unreferenced candidates.
- originals?page=1&size=25 checks Ready originals using object metadata.
- duplicates?page=1&size=25 groups Ready assets by SHA-256 and size within the tenant.

Inventory is a paginated, non-atomic observation, not a deletion authorization. Registered variant classification only validates prefix association, not individual manifest references. No object is deleted or quota released by these endpoints. Before destructive cleanup, implement persistent quarantine with reference checks across library, broadcast, ads and covers, recheck leases and signed URL lifetime, and reconcile object deletion/versioning. Existing small-file Pending recovery is still outstanding. No production migration or storage operation has been run.

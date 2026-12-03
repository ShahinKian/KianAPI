# Replica recovery checkpoint

GET /api/v1/tenants/{tenant}/media-replicas/{id}/recovery-url is PlatformAdmin-only and issues a two-minute signed download URL for a Verified original replica. It checks active tenant access, current asset identity/hash/size, current video watermark policy, and destination HEAD length. It does not recompute the full hash on every download; the client should compare SHA256 after recovery. This is a manual recovery facility, not automatic restore or playback failover. Previously issued signed URLs retain their original lifetime.

Archive candidate results now include hasVerifiedReplica. A verified copy is evidence of successful verification at the recorded time, not permission to delete the source or proof of current integrity. Physical cold archive and restore, replica cleanup, replication of HLS variants and resumable multipart transfers remain outstanding.

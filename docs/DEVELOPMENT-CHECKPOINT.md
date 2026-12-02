# Development checkpoint

All changes are on feature/multitenant-aod-vod, not main.

## Configuration
- .NET 10 SDK and centrally aligned 10.0.0 Microsoft packages are staged; existing csproj target declarations are overridden by Directory.Build.targets. Verify evaluated frameworks and restore/build before production; old OpenAPI and Ocelot dependencies may require adaptation.
- Existing SQL databases remain untouched. Review and apply database/library/001_initial.sql and database/media/001_initial.sql to separate empty databases, then set ConnectionStrings__Library and ConnectionStrings__Media. Advertising and Streaming scripts remain separate.
- Redis: ConnectionStrings__Redis. RabbitMQ: ConnectionStrings__RabbitMQ. S3: Storage__S3__Endpoint, AccessKey, SecretKey, Bucket. Use a private bucket with a trusted HTTPS endpoint. Credentials stay on server.
- Optional MediaWorker__Enabled=true requires ffprobe installed, a restricted execution environment, and network access to broker/storage. Worker validates container and stream metadata, not antivirus or full content safety. It does not transcode HLS. Reject unsupported formats; inspect rejected/pending assets. Broker retry is at-least-once, currently without dead-letter queue. Outbox and media status commit together; object upload is not transactional with SQL, so reconciliation and cleanup remain necessary.
- deploy/compose.infrastructure.yaml provides local Redis and RabbitMQ only. Copy deploy/.env.example to an untracked .env and replace placeholders. Do not expose ports or use default passwords in production.

## Remaining
Complete dynamic roles, old data migration, catalog/ad context integration, S3 multipart upload, malware scanning, HLS variants and processing, live ingest and failover, financial ledger, settlement, portal, analytics, OpenSearch, Prometheus/Grafana, test suite and load/security tests. The CI workflow is a compile gate, not evidence that the build passed. No database or live infrastructure has been deployed.

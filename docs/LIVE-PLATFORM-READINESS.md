# Live platform readiness checklist

Current phase 8 provides bounded pilots, not production continuous streaming. Keep all experimental flags off until the following are independently verified:

- Real API callback proxy + MediaMTX + SQL with valid/invalid publisher, disconnect, expiry and backup reconnect on isolated deployment.
- Continuous ABR audio/video and transport fencing across hosts; load and failover under representative audience concurrency.
- Resource limits, private volumes, archive orphan reconciliation, backup and recovery; separate recording retention and legal rights.
- Real archive remux to S3 and normal media processor; protected subscriber DVR/catch-up.
- Ad creative provisioning, real signed-url delivery and player integration; campaign revocation, independent impression verification and immutable accounting.
- Collect metrics for readiness age, admission conflicts, media failures, process resource limits, storage saturation and callback latency; no credentials or user identifiers in metric labels.
- Perform load testing in a disposable environment, not production. Record throughput, error rate and p95/p99 latency with hardware and scenario details. No capacity claim until measured.

SQL and media smoke tests are necessary but not a production acceptance test. Remaining features may be revisited alongside later phases only with explicit readiness gates.

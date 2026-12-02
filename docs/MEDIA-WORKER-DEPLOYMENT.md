# Separate media processing process

The API executable supports a dedicated generic host mode: dotnet Kian.InternetRadio.Api.dll --media-worker. This process does not start Kestrel, register public API routes, or initialize legacy Radio databases. It shares the media implementation and connects to the central Media SQL database, RabbitMQ and separate S3-compatible media storage.

On API nodes set MediaWorker__Enabled=false and MediaWorker__CleanupEnabled=false. Outbox dispatch may remain enabled on API nodes; SQL leases protect dispatch. On worker nodes set MediaWorker__Enabled=true and MediaWorker__OutboxEnabled=false if dispatch runs on API nodes. At least one dispatcher is required. Apply media SQL scripts through 006_processing before starting either node.

Build from the repository root: docker build -f deploy/Dockerfile.media-worker -t kian-media-worker:local .
Supply ConnectionStrings__Media, ConnectionStrings__RabbitMQ, Storage__S3__Endpoint, Storage__S3__AccessKey, Storage__S3__SecretKey and Storage__S3__Bucket through secrets. Mount a writable workspace at /media-work owned by the image app user. Set CPU, memory, process and disk quotas in deployment. No public inbound port is needed. The image has not yet been built or run in CI.

Set RabbitMQ consumer acknowledgement timeout higher than the six-hour job deadline, or adopt short-lived queue messages with durable SQL job polling before production. Existing seven-hour leases remain conservative. The kian.media.dead queue contains sanitized terminal failures and malformed event summaries. Delivery is at least once; administrative retry uses SQL asset state and rowversion, not replay of arbitrary dead-letter messages.

HLS uses six-second target segments. Client prebuffer, ABR switching and long-session manifest renewal must be validated independently. No zero-stall guarantee.

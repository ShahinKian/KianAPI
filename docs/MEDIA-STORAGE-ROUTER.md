# Storage routing checkpoint

The primary storage remains configured at Storage:S3. Additional trusted targets can be configured at Storage:Locations:<code> with Endpoint (HTTPS), Bucket, AccessKey, SecretKey and optional Region. Use secret configuration and unique codes; never reuse an existing code for a different bucket or server. API and workers require identical mappings. Missing targets fail closed rather than falling back to primary.

Delivery (original, HLS, preview and cover), multipart operations, original validation, logo reads and derivative uploads resolve the stored location code. Derivatives currently stay on the original asset's location. Expired multipart recovery resolves the original location. Inventory accepts a location query and original-size checks resolve persisted locations. Existing quarantine operations are still primary-only; do not use them to reconcile secondary objects. Capacity reconciliation is not yet a multi-location deletion proof. Do not manually relocate records.

New uploads still default to primary; tenant placement, capacity admission and secondary quarantine require additional changes before enabling non-primary writes. No real objects moved and no deployment or runtime test was performed.

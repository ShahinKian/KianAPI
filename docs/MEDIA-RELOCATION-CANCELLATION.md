# Relocation cancellation

Apply 024_relocation_cancellation.sql. POST {id}/cancel with rowVersion changes PendingVerification to CancelHeld only when no copy lease exists. Active workers must finish or be drained first. A held cancellation cannot be promoted or retried. Destination capacity remains charged. After seven days, POST {id}/confirm-cancelled checks current source identity, destination HEAD 404 and absence of multipart uploads with the canonical key prefix. Both maintenance flags must be enabled. Only then does the journal become Released; the source pointer is unchanged.

This is maintenance reconciliation, not automatic destination deletion. Operators must independently verify absence of historical object versions and stop all external writers before confirming. Do not delete the entire asset prefix because other variants may exist. No actual storage operation performed during development.

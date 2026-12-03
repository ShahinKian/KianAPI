# Additional disposal guards

Both retired HLS and replica deletion/reconciliation now query bucket versioning and outstanding multipart uploads before proceeding. Enabled or suspended versioning blocks operations; unavailable probe permissions fail the request rather than being ignored. This is a conservative compatibility restriction, not support for deleting historical versions. Object lock, external writers, backup verification and maintenance exclusivity still require operator controls. No production deletion performed.

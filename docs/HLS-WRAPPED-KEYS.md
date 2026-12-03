# Wrapped HLS master keys (self-hosted envelope provider)

Optional MediaProtection:HlsKeys:Source=WrappedSecret. Unlike plaintext mounted master keys, the envelope directory contains only encrypted master material. A separate read-only secret mount supplies 32-byte AES-256 wrapping keys. This is local envelope unwrapping, not a remote KMS or HSM.

Configuration:
- EnvelopeDirectory: absolute protected directory, each <masterVersion>.wrapped exactly 60 bytes (12 random nonce + 32 ciphertext + 16 GCM tag).
- WrappingKeyDirectory: separate absolute read-only secret mount, each <kekVersion>.key exactly 32 random bytes.
- WrappingVersions:<masterVersion>: corresponding KEK version identifier (letters/digits/hyphen, <=32).
- AAD UTF-8: kian:hls:master-envelope:v1:<masterVersion>:<kekVersion>.

Offline provisioning must generate independent random master keys and wrapping keys, use a unique cryptographically random nonce for every encryption under the same KEK, and authenticate the exact AAD. Store envelopes and KEKs separately; never commit either key material or wrapping credentials. All serving nodes must receive identical immutable version mappings. During maintenance KEKs may be rotated by externally rewrapping the same master bytes with a new KEK and nonce, staging matching files and mapping together before resuming traffic. Changing master bytes under an existing version is forbidden. Authentication failure, missing files or malformed sizes fail closed. No fallback to plaintext. Runtime reads the KEK and master into process memory, so a compromised application host can access keys; remote non-exportable KMS remains a separate future integration. No SQL changes. No runtime tests performed.

#!/usr/bin/env bash
# Exercise real S3 multipart behavior using a uniquely named disposable object in an existing test bucket.
set -euo pipefail
: "${KIAN_CLASSROOM_TEST_BUCKET:?Set dedicated synthetic-data-only test bucket}"
: "${AWS_ACCESS_KEY_ID:?Set restricted test credentials}"
: "${AWS_SECRET_ACCESS_KEY:?Set restricted test credentials}"
[[ "$KIAN_CLASSROOM_TEST_BUCKET" == kian-classroom-test-* ]] || { echo "Refusing non-test bucket"; exit 1; }
export AWS_DEFAULT_REGION="${AWS_DEFAULT_REGION:-us-east-1}"
export AWS_EC2_METADATA_DISABLED=true AWS_PAGER="" AWS_CLI_AUTO_PROMPT=off
unset AWS_ENDPOINT_URL AWS_ENDPOINT_URL_S3
s3=(aws --endpoint-url http://127.0.0.1:19000 --no-cli-pager s3api)
dir="$(mktemp -d)"
key="smoke/$(python3 -c 'import uuid; print(uuid.uuid4())')"
upload=""
cleanup() {
  if [[ -n "$upload" ]]; then
    "${s3[@]}" abort-multipart-upload --bucket "$KIAN_CLASSROOM_TEST_BUCKET" --key "$key" --upload-id "$upload" >/dev/null 2>&1 || true
  fi
  "${s3[@]}" delete-object --bucket "$KIAN_CLASSROOM_TEST_BUCKET" --key "$key" >/dev/null 2>&1 || true
  rm -rf "$dir"
}
trap cleanup EXIT
# Reject enabled/suspended versioning to avoid leaving historical test objects.
version="$("${s3[@]}" get-bucket-versioning --bucket "$KIAN_CLASSROOM_TEST_BUCKET" --query Status --output text)"
[[ "$version" == None || "$version" == Off ]] || { echo "Versioned test bucket not supported"; exit 1; }
dd if=/dev/urandom of="$dir/part1" bs=1M count=16 status=none
dd if=/dev/urandom of="$dir/part2" bs=1M count=6 status=none
cat "$dir/part1" "$dir/part2" > "$dir/source"
upload="$("${s3[@]}" create-multipart-upload --bucket "$KIAN_CLASSROOM_TEST_BUCKET" --key "$key" --query UploadId --output text)"
[[ -n "$upload" && "$upload" != None ]]
"${s3[@]}" upload-part --bucket "$KIAN_CLASSROOM_TEST_BUCKET" --key "$key" --upload-id "$upload" --part-number 1 --body "$dir/part1" >/dev/null
# New CLI invocation models reconnection: recover persisted part from provider.
"${s3[@]}" list-parts --bucket "$KIAN_CLASSROOM_TEST_BUCKET" --key "$key" --upload-id "$upload" > "$dir/parts.json"
python3 - "$dir/parts.json" <<'PY'
import json,sys
p=json.load(open(sys.argv[1]))["Parts"]
assert len(p)==1 and p[0]["PartNumber"]==1 and p[0]["Size"]==16*1024*1024 and p[0]["ETag"]
PY
"${s3[@]}" upload-part --bucket "$KIAN_CLASSROOM_TEST_BUCKET" --key "$key" --upload-id "$upload" --part-number 2 --body "$dir/part2" >/dev/null
"${s3[@]}" list-parts --bucket "$KIAN_CLASSROOM_TEST_BUCKET" --key "$key" --upload-id "$upload" > "$dir/parts.json"
python3 - "$dir/parts.json" "$dir/complete.json" <<'PY'
import json,sys
p=json.load(open(sys.argv[1]))["Parts"]
assert [(x["PartNumber"],x["Size"]) for x in p]==[(1,16*1024*1024),(2,6*1024*1024)]
json.dump({"Parts":[{"PartNumber":x["PartNumber"],"ETag":x["ETag"]} for x in p]},open(sys.argv[2],"w"))
PY
"${s3[@]}" complete-multipart-upload --bucket "$KIAN_CLASSROOM_TEST_BUCKET" --key "$key" --upload-id "$upload" --multipart-upload "file://$dir/complete.json" >/dev/null
upload=""
"${s3[@]}" get-object --bucket "$KIAN_CLASSROOM_TEST_BUCKET" --key "$key" "$dir/result" >/dev/null
[[ "$(sha256sum "$dir/source" | cut -d' ' -f1)" == "$(sha256sum "$dir/result" | cut -d' ' -f1)" ]]
"${s3[@]}" delete-object --bucket "$KIAN_CLASSROOM_TEST_BUCKET" --key "$key" >/dev/null
# Require explicit 404, not a generic access/network failure.
if "${s3[@]}" head-object --bucket "$KIAN_CLASSROOM_TEST_BUCKET" --key "$key" > /dev/null 2>"$dir/head-error"; then
  echo "Synthetic object still exists"; exit 1
fi
grep -Eq '\(404\)|\(NotFound\)|\(NoSuchKey\)' "$dir/head-error"
echo "S3 multipart reconnect, SHA-256 readback and synthetic cleanup passed"

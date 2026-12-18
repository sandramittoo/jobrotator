#!/usr/bin/env bash
# Regenerates src/lib/api-types/api.d.ts from the API's OpenAPI document.
# `dotnet build` writes api/openapi/v1.json (no env vars or database needed).
set -euo pipefail
cd "$(dirname "$0")/.."

dotnet build api/src/JobRotator.Api --nologo -v quiet
npx openapi-typescript api/openapi/v1.json -o src/lib/api-types/api.d.ts

#!/usr/bin/env bash
set -e

SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]:-$0}")" && pwd)"

dotnet run --project "$SCRIPT_DIR/src/PaddockMaster.Cli/PaddockMaster.Cli.csproj" -- "$@"

#!/usr/bin/env bash
set -e

SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]:-$0}")" && pwd)"

# Allow the app to run on an installed newer runtime when .NET 8 is unavailable.
export DOTNET_ROLL_FORWARD=Major

dotnet run -c Release --project "$SCRIPT_DIR/src/PaddockMaster.Cli/PaddockMaster.Cli.csproj" -- "$@"

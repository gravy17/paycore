#!/bin/sh
set -e

until dotnet --info >/dev/null 2>&1; do
  echo "Waiting for dotnet runtime..."
  sleep 1
done

exec dotnet PayCore.Api.dll

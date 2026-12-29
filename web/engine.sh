#!/bin/bash
# Compiles the gateway for the browser and puts it, with the measured results, where the demo page expects them.
set -euo pipefail
cd "$(dirname "$0")/.."
work=$(mktemp -d)
dotnet publish src/Gateway.Browser -c Release -o "$work"
rm -rf web/public/engine
mkdir -p web/public
cp -r "$work/wwwroot/_framework" web/public/engine
cp results/measurements.json web/public/
rm -r "$work"

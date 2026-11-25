#!/usr/bin/env bash
# Builds the `corpus` command from this checkout and installs it as a global .NET tool.
# Run it again to upgrade. Needs the .NET 10 SDK.
#
#   scripts/install.sh
#
# Set CORPUS_TOOL_PATH to install into that folder instead of globally.
set -euo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
out="$repo/artifacts/tool"
# A timestamped prerelease version, so every run counts as an upgrade.
version="0.0.0-local.$(date -u +%Y%m%d%H%M%S)"

if ! command -v dotnet >/dev/null 2>&1; then
    echo "error: dotnet not found. Install the .NET 10 SDK: https://dotnet.microsoft.com/download" >&2
    exit 1
fi

echo "Building corpus $version..."
mkdir -p "$out"
rm -f "$out"/SwilleyLabs.Corpus.*.nupkg
dotnet pack "$repo/src/Corpus.Cli/Corpus.Cli.csproj" -c Release -o "$out" -p:Version="$version" --nologo -v quiet

if [[ -n "${CORPUS_TOOL_PATH:-}" ]]; then
    target=(--tool-path "$CORPUS_TOOL_PATH")
    tools_dir="$CORPUS_TOOL_PATH"
else
    target=(--global)
    tools_dir="$HOME/.dotnet/tools"
fi

# `update` installs the tool if it isn't installed yet; --allow-downgrade lets a local
# build replace a newer published version.
dotnet tool update "${target[@]}" --add-source "$out" SwilleyLabs.Corpus --version "$version" --allow-downgrade

# The tool's launcher finds .NET in a few standard places or through DOTNET_ROOT.
# Homebrew and some Linux packages install it elsewhere.
resolve() { (cd "$1" 2>/dev/null && pwd -P) || true; }
runtime_dir="$(dotnet --list-runtimes | sed -n -E 's/^Microsoft\.NETCore\.App .*\[(.*)\/shared\/Microsoft\.NETCore\.App\]$/\1/p' | tail -n 1)"
runtime_dir="$(resolve "$runtime_dir")"
case "$runtime_dir" in
    "" | /usr/local/share/dotnet | /usr/share/dotnet | /usr/lib/dotnet | /usr/lib64/dotnet | "$(resolve "$HOME/.dotnet")") ;;
    *)
        if [[ "$(resolve "${DOTNET_ROOT:-/nonexistent}")" != "$runtime_dir" ]]; then
            # Homebrew's Cellar path changes on every upgrade; its opt/ link doesn't.
            suggestion="\"$runtime_dir\""
            if [[ "$runtime_dir" == */Cellar/dotnet/* ]] && command -v brew >/dev/null 2>&1; then
                suggestion="\"\$(brew --prefix dotnet)/libexec\""
            fi
            echo
            echo "note: .NET is installed in $runtime_dir, which the corpus launcher won't find on its own."
            echo "      Add this to your shell profile (~/.zshrc or ~/.bashrc):"
            echo "        export DOTNET_ROOT=$suggestion"
        fi
        ;;
esac

if [[ ":$PATH:" != *":$tools_dir:"* ]]; then
    echo
    echo "note: $tools_dir isn't on your PATH. Add this to your shell profile:"
    echo "        export PATH=\"\$PATH:$tools_dir\""
fi

echo
echo "Installed. Check it with: corpus --version"

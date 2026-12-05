#!/bin/bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
ARCH="$1"
APP="$2"
WORK="$ROOT/.local/macos/dependencies-$ARCH"
RUNTIME="$APP/Contents/Resources/Runtime"
MODELS="$APP/Contents/Resources/Models"
mkdir -p "$WORK" "$RUNTIME" "$MODELS"
# Fixed upstream tags: avoid silently changing engines between builds.
[[ -d "$WORK/llama/.git" ]] || git clone --depth 1 --branch b12758 https://github.com/ggml-org/llama.cpp.git "$WORK/llama"
[[ -d "$WORK/whisper/.git" ]] || git clone --depth 1 --branch v1.8.3 https://github.com/ggml-org/whisper.cpp.git "$WORK/whisper"
cmake -S "$WORK/llama" -B "$WORK/llama-build" -DCMAKE_BUILD_TYPE=Release -DCMAKE_OSX_ARCHITECTURES="$ARCH" \
  -DCMAKE_OSX_DEPLOYMENT_TARGET=13.3 -DGGML_NATIVE=OFF -DGGML_METAL=OFF -DGGML_OPENMP=OFF \
  -DLLAMA_OPENSSL=OFF -DCMAKE_DISABLE_FIND_PACKAGE_OpenSSL=TRUE -DLLAMA_BUILD_TESTS=OFF -DBUILD_SHARED_LIBS=OFF
cmake --build "$WORK/llama-build" --config Release --target llama-server -j 3
cmake -S "$WORK/whisper" -B "$WORK/whisper-build" -DCMAKE_BUILD_TYPE=Release -DCMAKE_OSX_ARCHITECTURES="$ARCH" \
  -DCMAKE_OSX_DEPLOYMENT_TARGET=13.3 -DGGML_NATIVE=OFF -DGGML_METAL=OFF -DGGML_OPENMP=OFF -DWHISPER_BUILD_TESTS=OFF -DBUILD_SHARED_LIBS=OFF
cmake --build "$WORK/whisper-build" --config Release --target whisper-cli -j 3
cp "$WORK/llama-build/bin/llama-server" "$RUNTIME/llama-server"
cp "$WORK/whisper-build/bin/whisper-cli" "$RUNTIME/whisper-cli"
cp "$WORK/llama/LICENSE" "$RUNTIME/llama-LICENSE"
cp "$WORK/whisper/LICENSE" "$RUNTIME/whisper-LICENSE"
# This app uses loopback HTTP only. Do not depend on a runner's Homebrew TLS libraries.
# Check portability before spending time downloading the large model files.
for BINARY in "$RUNTIME/llama-server" "$RUNTIME/whisper-cli"; do
  file "$BINARY" | grep "$ARCH" >/dev/null
  if otool -L "$BINARY" | tail -n +2 | grep -E '/opt/homebrew|/usr/local|/Users/runner|/private/tmp'; then
    echo "Non-portable runtime linkage detected" >&2; exit 1
  fi
done
curl --fail --location --retry 5 --output "$MODELS/whisper-small.en.bin" https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.en-q5_1.bin
curl --fail --location --retry 5 --output "$MODELS/qwen.gguf" https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF/resolve/main/qwen2.5-1.5b-instruct-q4_k_m.gguf
curl --fail --location --retry 5 --output "$MODELS/Qwen-LICENSE" https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF/resolve/main/LICENSE
# Never package an HTML error page as a model.
python3 - "$MODELS" <<'PY'
import pathlib, sys
root=pathlib.Path(sys.argv[1])
for name in ['whisper-small.en.bin', 'qwen.gguf']:
    path=root/name
    if path.stat().st_size < 10_000_000:
        raise SystemExit('Model download was unexpectedly small: '+name)
if (root/'qwen.gguf').open('rb').read(4) != b'GGUF':
    raise SystemExit('Qwen model is not GGUF')
PY
shasum -a 256 "$MODELS/"*.bin "$MODELS/"*.gguf > "$APP/Contents/Resources/model-checksums.sha256"

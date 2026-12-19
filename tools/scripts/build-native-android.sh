#!/usr/bin/env bash
# Build the native libraries the game loads that no NuGet package ships for Android (docs/android.md "Native libraries"): shaderc and
# OpenAL Soft for android-arm64, with 16 KB pages, into android-runtime/arm64-v8a, which Meitou.Android packs into the APK.
# Needs the NDK (ANDROID_NDK_HOME or ANDROID_NDK_ROOT), CMake, Ninja and git.
set -euo pipefail
ndk="${ANDROID_NDK_HOME:-${ANDROID_NDK_ROOT:?set ANDROID_NDK_HOME to the NDK}}"
root="$(cd "$(dirname "$0")/../.." && pwd)"
out="$root/android-runtime/arm64-v8a"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
strip="$(echo "$ndk"/toolchains/llvm/prebuilt/*/bin/llvm-strip)"
android=(-G Ninja -DCMAKE_TOOLCHAIN_FILE="$ndk/build/cmake/android.toolchain.cmake" -DANDROID_ABI=arm64-v8a
  -DANDROID_PLATFORM=android-33 -DANDROID_STL=c++_static -DCMAKE_BUILD_TYPE=Release
  -DCMAKE_SHARED_LINKER_FLAGS="-Wl,-z,max-page-size=16384")
mkdir -p "$out"

# A repository at one commit, into $work/$2.
fetch() {
  git init -q "$work/$2"
  git -C "$work/$2" fetch -q --depth 1 "https://github.com/$1.git" "$3"
  git -C "$work/$2" checkout -q FETCH_HEAD
}

# shaderc v2026.5 (Apache-2.0) with the glslang, SPIRV-Tools and SPIRV-Headers commits its DEPS names.
fetch google/shaderc shaderc a990be083b48bd2357fe0c2db553ca92ac125494
fetch KhronosGroup/glslang shaderc/third_party/glslang d1af4663be4afac702c852479b233a93272165b9
fetch KhronosGroup/SPIRV-Tools shaderc/third_party/spirv-tools bae21b0eccf2959ae63addd37723403a30eb1070
fetch KhronosGroup/SPIRV-Headers shaderc/third_party/spirv-headers fb1379425b16e58dcbdda7be0f8604a7f5cdce78
cmake -S "$work/shaderc" -B "$work/shaderc/build" "${android[@]}" -DSHADERC_SKIP_TESTS=ON -DSHADERC_SKIP_EXAMPLES=ON \
  -DSHADERC_SKIP_COPYRIGHT_CHECK=ON -DSPIRV_SKIP_EXECUTABLES=ON -DSPIRV_SKIP_TESTS=ON -DENABLE_GLSLANG_BINARIES=OFF
cmake --build "$work/shaderc/build" --target shaderc_shared
"$strip" --strip-unneeded -o "$out/libshaderc_shared.so" "$work/shaderc/build/libshaderc/libshaderc_shared.so"
cp "$work/shaderc/LICENSE" "$out/LICENSE-shaderc.txt"

# OpenAL Soft 1.25.2 (LGPL-2.0-or-later) with its OpenSL ES backend.
fetch kcat/openal-soft openal-soft b2c48f7718ef3fcf67921a8b6534c4914e328970
cmake -S "$work/openal-soft" -B "$work/openal-soft/build" "${android[@]}" -DALSOFT_UTILS=OFF -DALSOFT_EXAMPLES=OFF \
  -DALSOFT_TESTS=OFF -DALSOFT_INSTALL=OFF -DALSOFT_REQUIRE_OPENSL=ON
cmake --build "$work/openal-soft/build"
"$strip" --strip-unneeded -o "$out/libopenal.so" "$work/openal-soft/build/libopenal.so"
cp "$work/openal-soft/COPYING" "$out/LICENSE-OpenAL-Soft.txt"

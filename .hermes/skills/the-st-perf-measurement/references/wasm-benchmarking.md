# Benchmarking and Profiling .NET WebAssembly Builds

Topical reference for `the-st-perf-measurement` when running, profiling, or optimizing a `browser-wasm` build in headless Chrome.

## 1. Three .NET WebAssembly lowerings (and when to use each)

1. **Mono interpreter** (`Sdk="Microsoft.NET.Sdk.WebAssembly"`, `dotnet publish -c Release`)
   - Smallest shipped SDK payload; ~30× slower than native. Useful only as a baseline or for Debug fold verification.
2. **Mono AOT** (`-p:RunAOTCompilation=true -p:WasmStripILAfterAOT=true`)
   - Shipped in `wasm-tools`. Compiles IL to LLVM bitcode via `mono-aot-cross`, then `.bc → .o → .wasm` via Emscripten.
   - `WasmBitcodeCompileOptimizationFlag` and `EmccLinkOptimizationFlag` already default to `-O2` in Release (`EmccCompileOptimizationFlag` is `-Oz` for C glue only).
   - **Why it lags native on generic value-type coroutines:** Mono AOT compiles generic classes over value types (such as `Box<TStateMachine>`) using `GSHAREDVT` (shared generic value-type code) rather than concrete specializations — adding lazy-init checks, RGCTX lookups, shadow-stack spills, and indirect calls on every wake, and blocking inlining.
   - **Mono AOT flags to avoid:**
     - `WasmDedup=false`: inflates `.wasm` and regresses frame time.
     - Post-link `wasm-opt -O3` on Mono AOT: regresses frame time; `-O4` aborts in Binaryen `Flatten.cpp` with wasm-eh.
     - `-flto`: `wasm-ld` aborts with SIGABRT on Mono's LLVM bitcode.
     - `-O=unsafe`: `mono-aot-cross` aborts on `CoreLib`.
     - `-O=-gsharedvt`: ignored under `llvmonly`.
3. **NativeAOT-LLVM** (`Microsoft.DotNet.ILCompiler.LLVM` from the `dotnet-experimental` Azure feed)
   - CoreCLR's NativeAOT compiler (ILC) + LLVM targeting `browser-wasm`. No Mono runtime, no webcil IL assemblies, and **concrete generic specialization** for value types (eliminating `GSHAREDVT`).
   - Significantly faster and smaller than Mono AOT (single `dotnet.native.wasm`), and supports `-c Debug` for full fold verification.
4. **CoreCLR browser-wasm** (`-p:UseMonoRuntime=false`)
   - Pass `-p:WasmBuildNative=false` and clean `obj/` to use the prebuilt CoreCLR runtime pack without hitting native relink symbol errors in Release.
   - Runs in the CoreCLR IL interpreter unless ReadyToRun (`PublishReadyToRun=true`) is supported by the SDK; verify whether R2R is supported before benchmarking it as a fast path.

## 2. NativeAOT-LLVM `browser-wasm` recipe

Place the NativeAOT-LLVM `.csproj` in its own subdirectory (e.g. `tools/wasm-boot/nativeaot/`) rather than beside a Mono `WasmBoot.csproj` — two `.csproj` files in one folder cause `NETSDK1022` duplicate `Compile` items and `obj/` collisions (`CS0579` duplicate assembly attributes). Link the machine sources (excluding `obj/**;bin/**`) into a `net10.0-browser` project:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0-browser</TargetFramework>
    <RuntimeIdentifier>browser-wasm</RuntimeIdentifier>
    <OutputType>Exe</OutputType>
    <DotNetJsApi>true</DotNetJsApi>
    <PublishTrimmed>true</PublishTrimmed>
    <InvariantGlobalization>true</InvariantGlobalization>
    <NativeDebugSymbols>false</NativeDebugSymbols>
    <StackTraceSupport>false</StackTraceSupport>
    <DebugType>none</DebugType>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <UseAppHost>false</UseAppHost>
    <UsingBrowserRuntimeWorkload>false</UsingBrowserRuntimeWorkload>
    <UsingWasiRuntimeWorkload>false</UsingWasiRuntimeWorkload>
    <UsingEmscriptenWorkload>true</UsingEmscriptenWorkload>
    <IlcHostPackagePath>$(Pkgruntime_linux-x64_Microsoft_DotNet_ILCompiler_LLVM)</IlcHostPackagePath>
    <!-- Emscripten 6+ removed these from default EXPORTED_RUNTIME_METHODS; dotnet.runtime.js requires them. -->
    <EmccFlags>$(EmccFlags) -O3 -sEXPORTED_RUNTIME_METHODS=FS,FS_createDataFile,FS_createPath,HEAP8,HEAPU8,HEAP16,HEAPU16,HEAP32,HEAPU32,HEAPF32,HEAPF64,HEAP64,HEAPU64,UTF8ArrayToString,UTF8ToString,stringToUTF8,stringToUTF8Array,lengthBytesUTF8,stackSave,stackRestore,stackAlloc,runtimeKeepalivePop,runtimeKeepalivePush,safeSetTimeout,setValue,addRunDependency,removeRunDependency,maybeExit,wasmExports</EmccFlags>
    <EmccFlags Condition="'$(Configuration)' == 'Debug'">$(EmccFlags) -sINITIAL_MEMORY=1073741824 -sMAXIMUM_MEMORY=3221225472</EmccFlags>
    <RestoreAdditionalProjectSources>
      https://api.nuget.org/v3/index.json;
      https://pkgs.dev.azure.com/dnceng/public/_packaging/dotnet-experimental/nuget/v3/index.json;
    </RestoreAdditionalProjectSources>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.DotNet.ILCompiler.LLVM" Version="10.0.0-*" />
    <PackageReference Include="runtime.linux-x64.Microsoft.DotNet.ILCompiler.LLVM" Version="10.0.0-*" GeneratePathProperty="true" />
  </ItemGroup>
  <ItemGroup>
    <EmscriptenEnvVars Include="DOTNET_EMSCRIPTEN_LLVM_ROOT=$(EmscriptenUpstreamBinPath)" />
    <EmscriptenEnvVars Include="DOTNET_EMSCRIPTEN_BINARYEN_ROOT=$(EmscriptenSdkToolsPath)" />
    <EmscriptenEnvVars Include="DOTNET_EMSCRIPTEN_NODE_JS=$(EmscriptenNodeBinPath)node" />
    <EmscriptenEnvVars Include="EM_CACHE=$(EmscriptenCacheSdkCacheDir)" />
  </ItemGroup>
</Project>
```

Point MSBuild at the Emscripten pack already installed by `wasm-tools`:

```bash
EM_SDK=$(ls -d "$DOTNET_ROOT"/packs/Microsoft.NET.Runtime.Emscripten.*.Sdk.linux-x64/*/tools | sort -V | tail -1)
EM_NODE=$(ls -d "$DOTNET_ROOT"/packs/Microsoft.NET.Runtime.Emscripten.*.Node.linux-x64/*/tools/bin | sort -V | tail -1)
EM_CACHE_DIR=$(ls -d "$DOTNET_ROOT"/packs/Microsoft.NET.Runtime.Emscripten.*.Cache.linux-x64/*/tools/emscripten/cache | sort -V | tail -1)
dotnet publish -c Release -r browser-wasm \
  -p:EmscriptenSdkToolsPath="$EM_SDK" -p:EmscriptenUpstreamBinPath="$EM_SDK/bin" \
  -p:EmscriptenNodeBinPath="$EM_NODE/" -p:EmscriptenCacheSdkCacheDir="$EM_CACHE_DIR" -o "$out"
```

- In `main.js`, import `{ dotnet } from './dotnet.js'` (not `./_framework/dotnet.js`) and call `.withMainAssembly('<AssemblyName>')` before `.create()`.
- Post-link `wasm-opt -O3 --enable-simd --enable-exception-handling --enable-reference-types --enable-multivalue --enable-bulk-memory --enable-nontrapping-float-to-int` gives a small additional speedup on NativeAOT-LLVM's `dotnet.native.wasm`.
- Do not set `OptimizationPreference=Speed` (`--optimize-time`) on `ILCompiler.LLVM` without testing — it can hit an internal assertion in `LLVMCodegenCompilation`.

## 3. Profiling WebAssembly in headless Chrome (V8 CDP Profiler)

Never guess whether a WASM build is falling back to the interpreter or where frame time goes — sample it directly in V8:

1. **Preserve the WASM `name` section:** publish with `-p:WasmNativeStrip=false -p:WasmNativeDebugSymbols=true`.
   - **Pitfall:** do **not** rely on `-p:WasmEmitSymbolMap=true` (`dotnet.native.js.symbols`) when `WasmNativeStrip=true` — post-link `wasm-opt` renumbers WASM functions after the symbol map is written, silently mapping hot samples to unrelated function names.
2. **Capture samples via Playwright CDP:**
   ```js
   const cdp = await context.newCDPSession(page);
   await cdp.send('Profiler.enable');
   await cdp.send('Profiler.setSamplingInterval', { interval: 200 });
   await cdp.send('Profiler.start');
   // run workload
   const { profile } = await cdp.send('Profiler.stop');
   ```
3. Aggregate self hits and inclusive hits over `profile.samples` / `profile.nodes`. Inspect for `mono_interp_exec_method` (interpreter fallback) and `_GSHAREDVT_` (shared generic value-type dispatch).
4. To inspect actual emitted WASM for a hot function, disassemble the unstripped module with `wasm-dis` from the Emscripten pack (`tools/bin/wasm-dis`).

{
  config,
  lib,
  pkgs,
  ...
}:

let
  inherit (pkgs.stdenv) hostPlatform;
  inherit (pkgs) dotnetCorePackages;

  solution = "Roxy.slnx";
  strideSolution = "Roxy.Stride.slnx";
  aotSmoke = "tests/Roxy.Entities.AotSmoke/Roxy.Entities.AotSmoke.csproj";
  wasmSmoke = "tests/Roxy.Entities.WasmSmoke/Roxy.Entities.WasmSmoke.csproj";
  benchmarks = "benchmarks/Roxy.Entities.Benchmarks/Roxy.Entities.Benchmarks.csproj";
  rid = dotnetCorePackages.systemToDotnetRid hostPlatform.system;

  # The band that global.json asks for.
  sdk = dotnetCorePackages.sdk_10_0;
  band = "${lib.versions.majorMinor sdk.version}.${
    lib.substring 0 1 (lib.versions.patch sdk.version)
  }00";
  dotnet = dotnetCorePackages.combinePackages [
    sdk
    # Runs the net8.0 tests.
    dotnetCorePackages.runtime_8_0
    # The SDK is read-only, so `dotnet workload install` has to write to ~/.dotnet.
    (pkgs.writeTextDir "share/dotnet/metadata/workloads/${band}/userlocal" "")
  ];

  # Runs a ReSharper command on the modified (staged or not) and untracked C# files since HEAD, as `$changed`.
  # The Stride projects belong to Roxy.Stride.slnx and the Godot smoke to no solution, and CleanupCode fails when it
  # finds nothing to clean.
  onChangedFiles = command: ''
    files=("*.cs" ":(exclude)*/Roxy.Entities.Stride*" ":(exclude)tests/Roxy.Entities.Godot.Smoke/")
    tracked="$(git diff --name-only --diff-filter=d HEAD -- "''${files[@]}")"
    untracked="$(git ls-files --others --exclude-standard -- "''${files[@]}")"
    changed="$(printf '%s\n' "$tracked" "$untracked" | sed '/^$/d' | paste -sd ';')"
    if [[ -n $changed ]]; then
      dotnet tool restore
      ${command}
    else
      echo "No modified or new C# files."
    fi
  '';

  commands = {
    restore = "dotnet restore ${solution}";
    build = "dotnet build ${solution} -c Debug";
    buildRelease = "dotnet build ${solution} -c Release";
    test = "dotnet test --solution ${solution} -c Debug -- --minimum-expected-tests 1";
    testRelease = "dotnet test --solution ${solution} -c Release -- --minimum-expected-tests 1";
    format = ''
      ${onChangedFiles ''dotnet jb cleanupcode --profile="Built-in: Full Cleanup" --include="$changed" ${solution}''}
      git ls-files -z '*.md' ':(exclude)CHANGELOG.md' | xargs -0 -r oxfmt --write
    '';
    inspect = onChangedFiles ''dotnet jb inspectcode ${solution} --include="$changed" --stdout --format=Text --no-build --properties:Configuration=Debug'';
    lint = ''
      git ls-files -z '*.sh' | xargs -0 shellcheck
      git ls-files -z '*.sh' | xargs -0 shfmt --diff --indent 2 --case-indent
      ruff check --no-cache docs/brand
      ruff format --no-cache --check --line-length 120 docs/brand
      git ls-files -z '*.md' ':(exclude)CHANGELOG.md' | xargs -0 -r oxfmt --check
    '';
    strideRestore = ''
      dotnet restore tests/Roxy.Entities.Stride.Smoke.Restore
      dotnet restore ${strideSolution}
    '';
  };

  # The site has its own packages, which pnpm installs from its lock file.
  inSite = command: ''
    cd site
    pnpm install --frozen-lockfile
    ${command}
  '';

  # Executables linked in this environment do not look for libraries in the system.
  withLibraries = libraries: ''export LD_LIBRARY_PATH="${lib.makeLibraryPath libraries}"'';

  task = description: exec: {
    inherit description;
    exec = "set -euo pipefail\n${exec}";
    cwd = config.devenv.root;
    showOutput = true;
  };
in
{
  languages.dotnet = {
    enable = true;
    package = dotnet;
  };

  packages = [
    pkgs.jq
    pkgs.nixfmt
    pkgs.nodejs
    pkgs.oxfmt
    pkgs.pnpm
    pkgs.ruff
    pkgs.shellcheck
    pkgs.shfmt
    pkgs.unzip
  ]
  ++ lib.optionals hostPlatform.isLinux [
    pkgs.clang
    pkgs.zlib
  ];

  tasks = {
    "roxy:restore" = task "Restore the packages of the solution" commands.restore;
    "roxy:build" = task "Build the solution in Debug" commands.build;
    "roxy:build-release" = task "Build the solution in Release" commands.buildRelease;
    "roxy:test" = task "Run all tests in Debug" commands.test;
    "roxy:test-release" = task "Run all tests in Release" commands.testRelease;
    "roxy:format" = task "Clean up the modified and new C# files" commands.format;
    "roxy:inspect" = task "Inspect the modified and new C# files, after a Debug build" commands.inspect;
    "roxy:lint" = task "Check the shell and Python scripts" commands.lint;
    "roxy:validate" =
      task "Build, inspect, format, lint, and test in Debug and Release, in this order"
        (
          lib.concatStringsSep "\n" [
            commands.build
            commands.inspect
            commands.format
            commands.lint
            commands.buildRelease
            commands.test
            commands.testRelease
          ]
        );
    "roxy:benchmark" =
      task "Run the benchmarks in the quick mode" "dotnet run --project ${benchmarks} -c Release -- --quick";
    "roxy:benchmark-full" =
      task "Run the benchmarks in the full mode" "dotnet run --project ${benchmarks} -c Release";
    "roxy:pack" = task "Pack the packages of the solution into artifacts/packages" ''
      dotnet pack source/Roxy.Entities/Roxy.Entities.csproj -c Release -o artifacts/packages
      dotnet pack source/Roxy.Entities.Godot/Roxy.Entities.Godot.csproj -c Release -o artifacts/packages
      dotnet pack source/Roxy.Entities.Transforms/Roxy.Entities.Transforms.csproj -c Release -o artifacts/packages
    '';
    "site:dev" = task "Serve the site with the wiki on disk, and reload it when the site changes" (
      inSite "pnpm run dev"
    );
    "site:validate" =
      task "Check, test, and build the site, with the wiki on disk and with the releases only" (inSite ''
        pnpm run lint
        pnpm run test
        pnpm run build:working-tree
        pnpm run typecheck
        pnpm run build
      '');
    "site:preview" =
      task "Build the site with the wiki on disk and serve the result, with the search" (inSite ''
        pnpm run build:working-tree
        pnpm run preview
      '');
    "aot:smoke" = task "Run the smoke under the JIT on every target framework" ''
      for framework in net8.0 net10.0; do
        dotnet run --project ${aotSmoke} -c Release -f "$framework"
      done
    '';
    "aot:publish" = task "Publish the smoke with NativeAOT for ${rid} and run it" ''
      for framework in net8.0 net10.0; do
        output="artifacts/aot/$framework/${rid}"
        dotnet publish ${aotSmoke} -c Release -f "$framework" -r ${rid} -o "$output"
        (
          ${lib.optionalString hostPlatform.isLinux (withLibraries [ pkgs.icu ])}
          "./$output/Roxy.Entities.AotSmoke"
        )
      done
    '';
    "wasm:smoke" = task "Publish the smoke for browser-wasm and run it on Node.js" ''
      dotnet publish ${wasmSmoke} -c Release -o artifacts/wasm/browser-wasm
      node artifacts/wasm/browser-wasm/wwwroot/main.mjs
    '';
    "wasm:smoke-aot" = task "Do the same with Emscripten AOT, which needs the wasm-tools workload" ''
      dotnet publish ${wasmSmoke} -c Release -p:WasmAot=true -o artifacts/wasm/browser-wasm-aot
      node artifacts/wasm/browser-wasm-aot/wwwroot/main.mjs
    '';
  }
  // lib.optionalAttrs (hostPlatform.system == "x86_64-linux") {
    "godot:smoke" =
      task "Run the smoke in headless Godot 4.4 and 4.8" "./tests/Roxy.Entities.Godot.Smoke/run.sh";
    "stride:restore" =
      task "Restore the Stride solution and what its asset compiler needs" commands.strideRestore;
    "stride:validate" = task "Build, inspect, format, and test the Stride solution" ''
      ${commands.strideRestore}
      dotnet tool restore
      dotnet build ${strideSolution} -c Debug --no-restore
      ./.github/scripts/inspect-stride.sh
      dotnet jb cleanupcode --profile="Built-in: Full Cleanup" --include="source/Roxy.Entities.Stride/**.cs;tests/Roxy.Entities.Stride.Tests/**.cs;tests/Roxy.Entities.Stride.Smoke/**.cs" ${strideSolution}
      dotnet build ${strideSolution} -c Release --no-restore
      dotnet test --project tests/Roxy.Entities.Stride.Tests -c Debug -- --minimum-expected-tests 1
      dotnet test --project tests/Roxy.Entities.Stride.Tests -c Release -- --minimum-expected-tests 1
    '';
    "stride:smoke" = task "Run the Stride smoke under the JIT and NativeAOT, without a GPU" ''
      ${commands.strideRestore}
      export PATH="${lib.makeBinPath [ pkgs.xvfb-run ]}:$PATH"
      export VK_DRIVER_FILES="${pkgs.mesa}/share/vulkan/icd.d/lvp_icd.x86_64.json"
      export FONTCONFIG_FILE="${pkgs.makeFontsConf { fontDirectories = [ pkgs.liberation_ttf ]; }}"
      ${withLibraries [
        pkgs.icu
        pkgs.openal
        pkgs.stdenv.cc.cc.lib
        pkgs.vulkan-loader
        pkgs.libx11
        pkgs.libxcursor
        pkgs.libxext
        pkgs.libxfixes
        pkgs.libxi
        pkgs.libxrandr
        pkgs.libxscrnsaver
      ]}
      ./tests/Roxy.Entities.Stride.Smoke/run.sh
    '';
    "stride:pack" =
      task "Pack Roxy.Entities.Stride into artifacts/packages" "dotnet pack source/Roxy.Entities.Stride/Roxy.Entities.Stride.csproj -c Release -o artifacts/packages";
  };
}

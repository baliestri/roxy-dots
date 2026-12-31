# Roxy DOTS Changelog

## [1.6.0](https://github.com/baliestri/roxy-dots/compare/v1.5.0..v1.6.0) - 2026-12-31

### ⛰️  Features

- *(codeanalysis)* Report clones inside Execute - ([d90d7e5](https://github.com/baliestri/roxy-dots/commit/d90d7e5462a2bdd8ffeb2bab0b2ad050f3162180))
- *(entities)* Record clones in command buffers - ([790d144](https://github.com/baliestri/roxy-dots/commit/790d1446b1a29a1820c9055888f7561ce28c474e))
- *(entities)* Clone entities and the ones linked to them - ([c06b1b8](https://github.com/baliestri/roxy-dots/commit/c06b1b832e207e432b848f860225270278434396))
- *(entities)* Refer to deferred entities in recorded values - ([41599ce](https://github.com/baliestri/roxy-dots/commit/41599ce1134d3442c367a9abafaf1e61aa49b57a))
- *(entities)* Destroy, add, and remove through a query - ([6b41549](https://github.com/baliestri/roxy-dots/commit/6b4154962d07f4d40a9ca07c99aa82e205dea7c0))
- *(entities)* Count and check the entities of a query - ([dec6bc6](https://github.com/baliestri/roxy-dots/commit/dec6bc62f3cb3ed9849c3da1efe9420b4cf8b82f))
- *(transforms)* Clone a hierarchy with its root - ([5d6c30e](https://github.com/baliestri/roxy-dots/commit/5d6c30ec1c793aee36a699d8d99733411d172db2))
- *(transforms)* Keep hierarchies and world transforms - ([c2d5441](https://github.com/baliestri/roxy-dots/commit/c2d5441909c4ee00b3b2288350370f3fc34239b7))

### 📚 Documentation

- Describe cloning - ([35b3c37](https://github.com/baliestri/roxy-dots/commit/35b3c37ae464e3b5a4a21bcde3ea3efb6459dde2))
- Describe hierarchies - ([bbd261f](https://github.com/baliestri/roxy-dots/commit/bbd261f594bd770b6cde9e95390e8794d72f24d5))
- Describe deferred references - ([e73211b](https://github.com/baliestri/roxy-dots/commit/e73211be28434cbe04fecb8b6249a72da937f65c))
- Describe the operations of a query - ([33605c3](https://github.com/baliestri/roxy-dots/commit/33605c3fb7acf9e1019cd18d2102d0fdf1992b24))

### ⚡ Performance

- *(benchmarks)* Measure cloning - ([3a815bd](https://github.com/baliestri/roxy-dots/commit/3a815bdbac129aa316e6484a431fdc0ec9931bdb))
- *(benchmarks)* Measure hierarchies - ([34739a1](https://github.com/baliestri/roxy-dots/commit/34739a12137bdd2df0c1ef5e47e516529838a72c))
- *(benchmarks)* Measure deferred references - ([477f7bc](https://github.com/baliestri/roxy-dots/commit/477f7bc974e2400aa12015f5058dc7a43dd131d9))
- *(benchmarks)* Measure changes through a query - ([a3d5d04](https://github.com/baliestri/roxy-dots/commit/a3d5d0463d267e4f8f5e121110c74fecc11be674))

### 🧪 Testing

- *(codeanalysis)* Report changes through a query inside Execute - ([50834bd](https://github.com/baliestri/roxy-dots/commit/50834bddba0e9ab8d8cb1905cfefd7509aa58587))
- *(smoke)* Clone entities under NativeAOT and WebAssembly - ([1b84a98](https://github.com/baliestri/roxy-dots/commit/1b84a9861bba69d1e57546075e3f5be655258591))
- *(smoke)* Run hierarchies under NativeAOT and WebAssembly - ([f7c0a36](https://github.com/baliestri/roxy-dots/commit/f7c0a36357ac8a92460f6eeb3f0024500803ec10))
- *(smoke)* Refer to deferred entities under NativeAOT and WebAssembly - ([73f5c79](https://github.com/baliestri/roxy-dots/commit/73f5c793693a3c0e93d0b01bca8d7bd41e2b2e0e))
- *(smoke)* Change queries under NativeAOT and WebAssembly - ([0d7da90](https://github.com/baliestri/roxy-dots/commit/0d7da90331df6f50a943b10fd136ac94475d041f))

### ⚙️ Miscellaneous Tasks

- *(release)* Back-merge v1.5.0 into develop - ([2aa19aa](https://github.com/baliestri/roxy-dots/commit/2aa19aa32dca8e6c363c46ab5661a6138c3f0d12))
- Inspect without the caches of develop when projects change - ([0bf3904](https://github.com/baliestri/roxy-dots/commit/0bf390456eec8e196d76d290129e6bceaa23e3b9))
- Reuse the ReSharper caches of develop in pull requests - ([3b5c7d3](https://github.com/baliestri/roxy-dots/commit/3b5c7d363b8434732f6a3b419f4b99a08f16b60b))
- Install the WebAssembly workload only where it is used - ([be238af](https://github.com/baliestri/roxy-dots/commit/be238af2a0f7719ec655688cf74506e132cb29b5))

### Build

- *(smoke)* Restore the NativeAOT toolchain only to publish - ([e2f20b5](https://github.com/baliestri/roxy-dots/commit/e2f20b5aaf0377bb6d7ad905e00a0f1503f1f66d))
- *(transforms)* Pack and publish the package - ([0f216b3](https://github.com/baliestri/roxy-dots/commit/0f216b301955d15913734fa932efdadc276c535a))

## [1.5.0](https://github.com/baliestri/roxy-dots/compare/v1.4.0..v1.5.0) - 2026-12-29

### ⛰️  Features

- *(codeanalysis)* Report cleanup components that can be disabled - ([262939c](https://github.com/baliestri/roxy-dots/commit/262939cb8b186ae75933a5c5f6fac566e76e4214))
- *(codeanalysis)* Take buffers in generated systems - ([dfe0baf](https://github.com/baliestri/roxy-dots/commit/dfe0baf905de2d715e8c894039617094f8e43b42))
- *(codeanalysis)* Register and check buffer elements - ([3f5de3e](https://github.com/baliestri/roxy-dots/commit/3f5de3e49fc2de8fbf09b1012f72cc3a12b91df2))
- *(entities)* Keep cleanup components when an entity is destroyed - ([7e2ea1c](https://github.com/baliestri/roxy-dots/commit/7e2ea1c77f3d896d858015dc1e9ba2ff50470c78))
- *(entities)* Save buffers in snapshots - ([eaabb26](https://github.com/baliestri/roxy-dots/commit/eaabb2685d72aa3811b2e9bbb94fd9a64f7a1ad5))
- *(entities)* Fill buffers from commands and blueprints - ([5f9352c](https://github.com/baliestri/roxy-dots/commit/5f9352c6e7b6ff98c1abde2ce898e7a201df3e8e))
- *(entities)* Store buffers of elements per entity - ([531657b](https://github.com/baliestri/roxy-dots/commit/531657bc926f7f50a529d8998d7c9e89146a2c3d))

### 📚 Documentation

- Describe cleanup components - ([e6b4abe](https://github.com/baliestri/roxy-dots/commit/e6b4abe8913bb6ff845aa07d4b1b8df53f125e95))
- Describe buffers in generated systems - ([1d2a04a](https://github.com/baliestri/roxy-dots/commit/1d2a04aa49668ab4bcc5c43f2de3cd7c2cb04fa5))
- Describe buffers in commands, blueprints, and snapshots - ([926dfab](https://github.com/baliestri/roxy-dots/commit/926dfab312ae1ff3374013a8f0add5ea603ec3b2))
- Describe buffers - ([40329bd](https://github.com/baliestri/roxy-dots/commit/40329bd3a15ca1a820ec3fece9c57f140f5e1570))
- Set the project URL of the packages to the documentation site - ([af638ae](https://github.com/baliestri/roxy-dots/commit/af638ae62f5e8592dfef0635dc7d09576195e0d1))
- Link the package pages to the documentation site - ([30b2858](https://github.com/baliestri/roxy-dots/commit/30b2858940ee4d93965b2fe8ef9ca3bce82ba06c))

### ⚡ Performance

- *(benchmarks)* Measure destroying and cleaning up - ([c94eef2](https://github.com/baliestri/roxy-dots/commit/c94eef256e6868192f919049d02ac039a053909d))
- *(benchmarks)* Compare a system with buffers with the loop by hand - ([2b4f92f](https://github.com/baliestri/roxy-dots/commit/2b4f92ff984a2cb4674f342a641bde3f0af8af7b))
- *(benchmarks)* Measure creating and saving buffers - ([21903f9](https://github.com/baliestri/roxy-dots/commit/21903f92295be0f7e776dc6900632b37367cd8b4))
- *(benchmarks)* Measure buffers against fixed arrays and native lists - ([2bd5eb3](https://github.com/baliestri/roxy-dots/commit/2bd5eb3ef233d0e413f3546f6a0b4d7dad9f5d67))

### 🧪 Testing

- *(smoke)* Clean up entities under NativeAOT and WebAssembly - ([b562a76](https://github.com/baliestri/roxy-dots/commit/b562a76d128050b5e99abb1853eb110166e9c7fa))
- *(smoke)* Run systems with buffers under NativeAOT and WebAssembly - ([0d32c84](https://github.com/baliestri/roxy-dots/commit/0d32c848b1ff148f2a6eda892bbfe706285cfbab))
- *(smoke)* Fill and save buffers under NativeAOT and WebAssembly - ([6cc58ce](https://github.com/baliestri/roxy-dots/commit/6cc58cea473ba142d1f5fef4ec7940d5ad7e52ab))
- *(smoke)* Use buffers under NativeAOT and WebAssembly - ([666f6fa](https://github.com/baliestri/roxy-dots/commit/666f6fac605746c0c7e63ee2c2addd23db772d36))

### ⚙️ Miscellaneous Tasks

- *(release)* Merge branch 'release/v1.5.0' into main - ([63e9504](https://github.com/baliestri/roxy-dots/commit/63e9504f6cd0aa722aa962163555d26f182ddf94))
- *(release)* Back-merge v1.4.0 into develop - ([111516c](https://github.com/baliestri/roxy-dots/commit/111516cbfbb70e347fab12a054db1e0958d2ea30))

## [1.4.0](https://github.com/baliestri/roxy-dots/compare/v1.3.0..v1.4.0) - 2026-12-28

### ⛰️  Features

- *(codeanalysis)* Generate snapshot migrations from attributes - ([9818c3f](https://github.com/baliestri/roxy-dots/commit/9818c3f03510ad0bddf7b98cfa769a57dc1892f3))
- *(codeanalysis)* Report blueprint creations inside Execute - ([3c01d3a](https://github.com/baliestri/roxy-dots/commit/3c01d3a1b0aae3bdfa7e8ba4208e7f4228d5a29b))
- *(codeanalysis)* Accept component lookups in systems - ([8ae8748](https://github.com/baliestri/roxy-dots/commit/8ae874848ad66eb7433ce3cb53c3b226f41ff4fe))
- *(entities)* Migrate components and resources of older snapshots - ([b8d43d6](https://github.com/baliestri/roxy-dots/commit/b8d43d6d719361243ae2e278d359d6b3ebc5806f))
- *(entities)* Create entities from blueprints - ([e115568](https://github.com/baliestri/roxy-dots/commit/e115568f09a3eea0f03cb2accc470bd3bd798c2e))
- *(entities)* Look up components of any entity from a query - ([210f3c6](https://github.com/baliestri/roxy-dots/commit/210f3c6573b6943fd2b2119cb6a0d7e0383fb41b))
- *(site)* Show the documentation, the search, and the changelog - ([fbb090d](https://github.com/baliestri/roxy-dots/commit/fbb090d8f3d307fc25656f53f7bf843b8ecfc4b8))
- *(site)* Read the wiki and the changelog of every release - ([8453dcf](https://github.com/baliestri/roxy-dots/commit/8453dcf6119c6940c230d3b3904010d0655b0f96))
- Add an icon to the packages - ([41b7d53](https://github.com/baliestri/roxy-dots/commit/41b7d534ce79148357cd3a079d4ab9220cc4d9d0))

### 🐛 Bug Fixes

- *(codeanalysis)* Report inputs less accessible than the system - ([77c6b09](https://github.com/baliestri/roxy-dots/commit/77c6b09bb994740419ffc7232069badf3bc0b43b))
- *(codeanalysis)* Report file-local types in systems and modules - ([2ae8b39](https://github.com/baliestri/roxy-dots/commit/2ae8b390e0612c93b199c88cb90d2c804cc82c96))
- *(codeanalysis)* Report file-local types that a module cannot name - ([1d7e8df](https://github.com/baliestri/roxy-dots/commit/1d7e8df06cced1e2bae1d3d4413da52fbcc2c360))
- *(entities)* Split restored chunks that exceed the capacity of the target - ([7162123](https://github.com/baliestri/roxy-dots/commit/71621233a6d2ecc64e285b917f836ac04e237110))
- *(entities)* Name the native collection in disposed errors - ([8a4acae](https://github.com/baliestri/roxy-dots/commit/8a4acaeeee5427b5214ce0010572a7a967109b08))
- *(entities)* Avoid a JIT-time allocation in the command buffer guard - ([32fa804](https://github.com/baliestri/roxy-dots/commit/32fa804d743f9e6bed826d7d9772bab5f9ecd3a5))
- *(godot)* Suppress a false inspection finding on tags that can be disabled - ([f397d7c](https://github.com/baliestri/roxy-dots/commit/f397d7c2e015082fb7bbe0d87e9137fcf9dcd5dc))

### 📚 Documentation

- *(brand)* Show Roxy in the logo, icons, and social preview - ([fbfc7e2](https://github.com/baliestri/roxy-dots/commit/fbfc7e22cb2317faf22d0c6a033af8d361d408f4))
- *(contributing)* Describe the documentation site - ([ad01604](https://github.com/baliestri/roxy-dots/commit/ad0160403e66de4e9538314abfaca224ceb50628))
- *(readme)* Link the documentation site and NuGet - ([258abb5](https://github.com/baliestri/roxy-dots/commit/258abb557846b96ec486f719ccbfcc365fdd47b0))
- *(stride)* Add measured results and the sample - ([fa664d7](https://github.com/baliestri/roxy-dots/commit/fa664d791942804bfb1d2f82aebee3877b7da0f3))
- *(wiki)* Describe the accessibility an input type needs - ([21c1b4f](https://github.com/baliestri/roxy-dots/commit/21c1b4f336f5ca405aed0b418da9919469987962))
- *(wiki)* Add a MonoGame and FNA guide - ([56a6c52](https://github.com/baliestri/roxy-dots/commit/56a6c526f0cb4088a299240e82d6ffd2cfe2172d))
- Align Markdown tables with oxfmt - ([e925fde](https://github.com/baliestri/roxy-dots/commit/e925fdef6fec4400edb4852a636e8a22063f16be))
- Describe snapshot migration with modules - ([0ff1c5c](https://github.com/baliestri/roxy-dots/commit/0ff1c5c77e5401a6269549fcbeea01b94d014edf))
- Describe snapshot migration - ([03e4aa7](https://github.com/baliestri/roxy-dots/commit/03e4aa75a348f453b3a2a7f90bb0ebc1694d932e))
- Describe entity blueprints - ([4129625](https://github.com/baliestri/roxy-dots/commit/4129625a9c0994c4cb06189a854ea6cf6586e449))
- Describe creation with components in one step - ([c20f3e0](https://github.com/baliestri/roxy-dots/commit/c20f3e0c1c3dda1b5ebd8cc5e3e0ee88be9f4da2))
- Describe component lookups - ([582d6f2](https://github.com/baliestri/roxy-dots/commit/582d6f27ac51f9b446e5f5493b5535ff1bd4889f))
- Add the logo and the social preview image - ([255ee05](https://github.com/baliestri/roxy-dots/commit/255ee05992d8f7958b6887fa1f9ce2e766bbfcc7))

### ⚡ Performance

- *(benchmarks)* Measure restores with a converted component - ([5af3a60](https://github.com/baliestri/roxy-dots/commit/5af3a602b264976b393d6354da56a5fc1f2cbd9d))
- *(benchmarks)* Measure creation from blueprints - ([f9d0a18](https://github.com/baliestri/roxy-dots/commit/f9d0a1876e8ece04647b9731c45baa10ebd057fe))
- *(benchmarks)* Measure creation by number of components - ([161c065](https://github.com/baliestri/roxy-dots/commit/161c0657ffd2ec0059dab5876f6fa494ed5cebe5))
- *(benchmarks)* Compare lookups with random access through a scope - ([c8d6b21](https://github.com/baliestri/roxy-dots/commit/c8d6b21197c09b87c925fd0bcab8645c28dc8857))
- *(entities)* Create recorded entities directly in their final archetype - ([1daaa76](https://github.com/baliestri/roxy-dots/commit/1daaa76104ef2e002ae75a75b8fd860095f5f69b))

### 🧪 Testing

- *(smoke)* Migrate a snapshot through a generated module - ([34ec7a3](https://github.com/baliestri/roxy-dots/commit/34ec7a3ec473de98c4930080751921ccc82c22be))
- *(smoke)* Migrate a snapshot under NativeAOT and WebAssembly - ([14f84a3](https://github.com/baliestri/roxy-dots/commit/14f84a3191c8184ceed3c715e43ff590957078c1))
- *(smoke)* Create entities from blueprints - ([e1d7e75](https://github.com/baliestri/roxy-dots/commit/e1d7e75e418c2b13897cf69f3e0239479da36046))
- *(smoke)* Check that recorded creations skip intermediate archetypes - ([9cdd4e2](https://github.com/baliestri/roxy-dots/commit/9cdd4e283dfa76bbabf718087211841c30ef30b5))
- *(smoke)* Run component lookups under NativeAOT and WebAssembly - ([fc1d6e7](https://github.com/baliestri/roxy-dots/commit/fc1d6e7b3a395d38081f9af4acf0f893a27afcff))

### ⚙️ Miscellaneous Tasks

- *(benchmarks)* Justify component fields that are only written - ([08cbf02](https://github.com/baliestri/roxy-dots/commit/08cbf02f73711d398fc8d1f87e9fd067bec956a0))
- *(release)* Merge branch 'release/v1.4.0' into main - ([528bc1a](https://github.com/baliestri/roxy-dots/commit/528bc1a3488500b897be37b43b7063a6d5d84ffc))
- *(release)* Back-merge v1.3.0 into develop - ([8c1ea27](https://github.com/baliestri/roxy-dots/commit/8c1ea278d861c07df6ee486fc8ecdffd6fa4740a))
- *(site)* Check and publish the site - ([e4421ec](https://github.com/baliestri/roxy-dots/commit/e4421ec418aad6848d1ca9890907642543a4b020))
- Add CODEOWNERS - ([fc9dd59](https://github.com/baliestri/roxy-dots/commit/fc9dd59e980d4e2d3856339e991a9eca9caf72f0))
- Check the package icon - ([f373307](https://github.com/baliestri/roxy-dots/commit/f373307161b2fb5e9125cbd7b974661c1024ebfa))

### Build

- *(devenv)* Add the tasks of the site - ([d1f3949](https://github.com/baliestri/roxy-dots/commit/d1f3949b052047c52a382f7ae609eacf81473696))
- *(devenv)* Format and check Markdown with oxfmt - ([10bfa85](https://github.com/baliestri/roxy-dots/commit/10bfa8529041f19f3326c63441dd1324e0f9631d))
- *(devenv)* Replace the mise tasks with a development environment - ([2c1fe4c](https://github.com/baliestri/roxy-dots/commit/2c1fe4c14964c087ee71fa0f57359e4ceaeda2db))

## [1.3.0](https://github.com/baliestri/roxy-dots/compare/v1.2.0..v1.3.0) - 2026-12-23

### ⛰️  Features

- *(codeanalysis)* Generate entity reference mappers in modules - ([5c39cf6](https://github.com/baliestri/roxy-dots/commit/5c39cf6db6d9e4d66b929778a94a7b3034944ab1))
- *(entities)* Map entity references when restoring snapshots - ([7d2488d](https://github.com/baliestri/roxy-dots/commit/7d2488df820d8847950d891fbd52b78395ce2b2a))
- *(stride)* Draw crowds through one instanced model - ([4f32b0e](https://github.com/baliestri/roxy-dots/commit/4f32b0e2a2e8cffb41dfbb373a13a05d8e3907f8))
- *(stride)* Pack crowd transforms and their inverses - ([32430bc](https://github.com/baliestri/roxy-dots/commit/32430bc23034c0c78de21e0fc83aa52701278efa))
- *(stride)* Add the package and the instance transform - ([84e821c](https://github.com/baliestri/roxy-dots/commit/84e821ceb6c38f36af7b879158615a9e90ba8573))

### 🐛 Bug Fixes

- *(codeanalysis)* Map entity fields marked as obsolete errors - ([e90993d](https://github.com/baliestri/roxy-dots/commit/e90993d74baa02cb0198d46af74fc8ca05bf25a6))
- *(codeanalysis)* Accept record struct declarations - ([bdb7106](https://github.com/baliestri/roxy-dots/commit/bdb7106918d486751a79560dbf43254f1056e9a2))
- *(entities)* Ship XML documentation in the packages - ([a7935e6](https://github.com/baliestri/roxy-dots/commit/a7935e6de4635b2b5c578890c1b9273b41088b89))

### 📚 Documentation

- *(entities)* Describe automatic entity references - ([177e3ec](https://github.com/baliestri/roxy-dots/commit/177e3ec9788fcabe8e7421d51533920519703fa9))
- *(godot)* Show the sample and its results - ([3488bf4](https://github.com/baliestri/roxy-dots/commit/3488bf45a009cd9e445e1420954b417455e4579a))
- *(stride)* Describe the Stride integration - ([ce2d065](https://github.com/baliestri/roxy-dots/commit/ce2d065a817e3e7e75e50fb9ff64229cf9e137a5))
- *(wiki)* Explain the compiler older SDKs need - ([017576b](https://github.com/baliestri/roxy-dots/commit/017576b3768c569fe24af2944345367181414c19))
- *(wiki)* State that record struct is accepted - ([8fa46f0](https://github.com/baliestri/roxy-dots/commit/8fa46f05f87ac179dd271a64c2e31285398cbcb8))

### 🧪 Testing

- *(entities)* Restore entity references in the smokes - ([9217868](https://github.com/baliestri/roxy-dots/commit/9217868f38d8dcfd76e9f9b85a1e06189d06225e))
- *(stride)* Compare a crowd with one Stride entity per item - ([32f8548](https://github.com/baliestri/roxy-dots/commit/32f8548d14b0266216abda0c0db4e3dcae1a7490))

### ⚙️ Miscellaneous Tasks

- *(release)* Merge branch 'release/v1.3.0' into main - ([cc29565](https://github.com/baliestri/roxy-dots/commit/cc29565c6e121a1d56efed19d6166afde1009339))
- *(release)* Back-merge v1.2.0 into develop - ([841035e](https://github.com/baliestri/roxy-dots/commit/841035eabc6f568c07fc0a0c1035e9abf28f49da))
- *(stride)* Check formatting, inspection, and packaging - ([a3409d5](https://github.com/baliestri/roxy-dots/commit/a3409d599836f9bb9239fe2c2e822d5eff76ff78))
- Validate the Stride package - ([39ac6f8](https://github.com/baliestri/roxy-dots/commit/39ac6f8645ae830cd7998553e4aa03c17b7feb62))
- Make the formatting script executable - ([ab6481c](https://github.com/baliestri/roxy-dots/commit/ab6481c1ad796e6516db6d639d1fb9cf9d49af9e))
- Check the formatting of changed files only - ([131d2b0](https://github.com/baliestri/roxy-dots/commit/131d2b0d6826ecfe91d7a2905a46cb282d9be1a0))

## [1.2.0](https://github.com/baliestri/roxy-dots/compare/v1.1.0..v1.2.0) - 2026-12-22

### ⛰️  Features

- *(entities)* Support net8.0 alongside net10.0 - ([8ca141e](https://github.com/baliestri/roxy-dots/commit/8ca141ebbc8dde57834297497d3f31c660cc7bbb))
- *(godot)* Draw crowds through MultiMesh - ([30161ab](https://github.com/baliestri/roxy-dots/commit/30161ab7005d4d9c83fa655aa69a2d25753ee7bf))
- *(godot)* Pack crowd transforms into one native buffer - ([02b4a8e](https://github.com/baliestri/roxy-dots/commit/02b4a8e3f0613e12e3a7231bd36e69ebc703a3a1))
- *(godot)* Add the package and the instance transform - ([7d253c9](https://github.com/baliestri/roxy-dots/commit/7d253c9f0a41ca8c7a4c05b7e8a8e1a32c01be28))

### 📚 Documentation

- *(godot)* Describe the Godot integration - ([0169825](https://github.com/baliestri/roxy-dots/commit/01698254bd5c717aab6ea2e4ccc67b42df2785c1))
- Describe net8.0 support - ([cecebca](https://github.com/baliestri/roxy-dots/commit/cecebca4c1c0d4f92fd062dca7401e7d0b6f666f))
- Recommend Unity DOTS for Unity projects - ([72369bb](https://github.com/baliestri/roxy-dots/commit/72369bbeb1999a0583751d597905193bcfe495ca))

### 🧪 Testing

- *(codeanalysis)* Keep generated code within C# 12 - ([78809a2](https://github.com/baliestri/roxy-dots/commit/78809a2fb7dd75c6bce0c22bd850d7e40bc3023c))

### ⚙️ Miscellaneous Tasks

- *(release)* Merge branch 'release/v1.2.0' into main - ([b3d113a](https://github.com/baliestri/roxy-dots/commit/b3d113a17f8623ec0cdce83172886f23506117f9))
- *(release)* Pack and publish Roxy.Entities.Godot - ([edeca14](https://github.com/baliestri/roxy-dots/commit/edeca143566e8ea1902d27367792acf89ec255a7))
- *(release)* Back-merge v1.1.0 into develop - ([4cc42cf](https://github.com/baliestri/roxy-dots/commit/4cc42cfedcf2bee6f249fa12f33e1c373b90f324))
- Make the Godot and packaging scripts executable - ([99f3604](https://github.com/baliestri/roxy-dots/commit/99f3604f250d6d432c052421039682fc8961928b))
- Run the Godot smokes - ([715a84b](https://github.com/baliestri/roxy-dots/commit/715a84ba660654a367fc86b4131b2557d7547308))
- Stop repeating CI after a merge - ([9ed9355](https://github.com/baliestri/roxy-dots/commit/9ed9355d5e96623aa71ee21b95a19c3670fac579))
- Run osx-arm64 on a Namespace runner - ([001f38c](https://github.com/baliestri/roxy-dots/commit/001f38c6f69ae26ae04ed82a6801db37cd208670))
- Run tests and NativeAOT natively on win-arm64 - ([d4bbd9e](https://github.com/baliestri/roxy-dots/commit/d4bbd9e1cf65e6aa06323e9987889d3470f5df08))
- Verify the net8.0 and net10.0 targets - ([a328736](https://github.com/baliestri/roxy-dots/commit/a32873651b7d987a27efad52020eae4ee6f4d1dc))

## [1.1.0](https://github.com/baliestri/roxy-dots/compare/v1.0.0..v1.1.0) - 2026-12-22

### ⛰️  Features

- *(codeanalysis)* Hash component fields in generated modules - ([980d59c](https://github.com/baliestri/roxy-dots/commit/980d59cfd641320c555cce6d2a293168df850823))
- *(entities)* Refuse snapshots whose component layout changed - ([7a236cf](https://github.com/baliestri/roxy-dots/commit/7a236cf0717c5a1d61c8a60a9856abb4060e6832))

### 🐛 Bug Fixes

- *(entities)* Reserve room for resource claims when a batch opens - ([05214d4](https://github.com/baliestri/roxy-dots/commit/05214d46e78d000751eb4b5703a9346addb1f4fd))
- *(entities)* Run jobs on the calling thread once the worker pool is disposed - ([d02c6b7](https://github.com/baliestri/roxy-dots/commit/d02c6b71c7f749f077b9bde5838e1c25a54a46ec))
- *(entities)* Wait on monitors instead of Lock where threads meet - ([2d37687](https://github.com/baliestri/roxy-dots/commit/2d3768787ec8cec2e53d0ef93e3b9407e7bcc23a))

### 📚 Documentation

- *(package)* Use the real attribute names in the NuGet readme - ([cca2142](https://github.com/baliestri/roxy-dots/commit/cca214250377e2ae7ff50f31a8fbc94363ac580a))
- *(readme)* Document NuGet installation - ([44940b7](https://github.com/baliestri/roxy-dots/commit/44940b74849cff3531c1bcd20fe66a02cfa06fd9))
- *(readme)* Add samples section linking to roxy-dots-samples - ([bd5e073](https://github.com/baliestri/roxy-dots/commit/bd5e0732ab9fe60ba3083d6aacf415468b105f6e))
- *(wiki)* Explain layout hashes and snapshot format version 2 - ([58f04ab](https://github.com/baliestri/roxy-dots/commit/58f04ab97fd2352d391b214933ab814b1a57d4fd))
- *(wiki)* Document jobs, native collections, and snapshots - ([238f6b8](https://github.com/baliestri/roxy-dots/commit/238f6b80fb9eeb892bd1b415241af036364c2f12))
- *(wiki)* Update getting started for the published package - ([6b2a8a0](https://github.com/baliestri/roxy-dots/commit/6b2a8a05ee7a29a5e9a664be47fc5689f999bd4e))

### ⚡ Performance

- *(benchmarks)* Measure jobs, native collections, allocators, and snapshots - ([81f5655](https://github.com/baliestri/roxy-dots/commit/81f56557bbc5ccaf13a4bfd10d7cc5e5cbc566ad))

### ⚙️ Miscellaneous Tasks

- *(editorconfig)* Add interface and type parameter naming rules - ([8ca468b](https://github.com/baliestri/roxy-dots/commit/8ca468b3ff1373c24e15e859b1e2e4d9d5be4c67))
- *(release)* Merge branch 'release/v1.1.0' into main - ([2c6971f](https://github.com/baliestri/roxy-dots/commit/2c6971fc857f34c2ff2f9377707165edafaf8485))
- *(release)* Back-merge v1.0.0 into develop - ([6a3b8a0](https://github.com/baliestri/roxy-dots/commit/6a3b8a0d2119089076c07546c6105fb623dc472d))

## [1.0.0] - 2026-12-21

### ⛰️  Features

- *(codeanalysis)* Declare what a generated system reads and writes - ([3d63292](https://github.com/baliestri/roxy-dots/commit/3d63292f40210bbfa82e027383c61e09efd8f5ae))
- *(codeanalysis)* Let a parallel system record commands - ([d4bace3](https://github.com/baliestri/roxy-dots/commit/d4bace3e3629aacd6928d2a87af31fc2887c5f12))
- *(codeanalysis)* Remove a parallel attribute that has no effect - ([f5a4f7c](https://github.com/baliestri/roxy-dots/commit/f5a4f7ca383cc610da48a28fa59a1e3da3508736))
- *(codeanalysis)* Diagnose parallel systems that are not safe - ([59d4900](https://github.com/baliestri/roxy-dots/commit/59d4900daf7fff59ce43c5617746d9325db5f5fe))
- *(codeanalysis)* Run a system marked as parallel on the worker pool - ([503d4da](https://github.com/baliestri/roxy-dots/commit/503d4da421b449a4e1ed71b411b630bcea113714))
- *(codeanalysis)* Remove order constraints that are wrong or repeated - ([330ff8f](https://github.com/baliestri/roxy-dots/commit/330ff8f181a6fada647ff708225212786b70ff6d))
- *(codeanalysis)* Diagnose order constraints that cannot work - ([5b02be1](https://github.com/baliestri/roxy-dots/commit/5b02be1b70233679469374a1abf079ef5f2296ad))
- *(codeanalysis)* Declare the order of a system with attributes - ([5ef67f4](https://github.com/baliestri/roxy-dots/commit/5ef67f423a77ef5e6a5f0d081043175c23064118))
- *(codeanalysis)* Skip disabled rows in generated runners - ([cdaa746](https://github.com/baliestri/roxy-dots/commit/cdaa746cf0b2dace95ead2fc859d822a0851e5eb))
- *(codeanalysis)* Run systems only over changed chunks - ([51e91a4](https://github.com/baliestri/roxy-dots/commit/51e91a48e278cb708d672c9dee58bfebe7152297))
- *(codeanalysis)* Take optional components in Execute - ([16cc790](https://github.com/baliestri/roxy-dots/commit/16cc790caa1a238c707854d0c5c2d89a25cbd3e2))
- *(codeanalysis)* Make generated systems schedulable - ([301598a](https://github.com/baliestri/roxy-dots/commit/301598ad614ad6d04d903ed28c80348550cbdf90))
- *(codeanalysis)* Accept a command buffer as an Execute parameter - ([8d6667a](https://github.com/baliestri/roxy-dots/commit/8d6667a30ace32b78239352a808879af7de85c29))
- *(codeanalysis)* Report resource changes inside Execute - ([e749662](https://github.com/baliestri/roxy-dots/commit/e74966261609d771cb04ca8879e58c74a15452b4))
- *(codeanalysis)* Pass World resources to generated runners - ([3e22f13](https://github.com/baliestri/roxy-dots/commit/3e22f1339f82c29a8e1e0b3711c5cde244361d72))
- *(codeanalysis)* Warn about structural calls inside Execute - ([33e5f7a](https://github.com/baliestri/roxy-dots/commit/33e5f7a619064c93a4430324c4bf3602568d2a81))
- *(codeanalysis)* Report oversized components, large inputs and redundant filters - ([4ae6001](https://github.com/baliestri/roxy-dots/commit/4ae6001c9ec56b6e263ff807e6978774ce575d0d))
- *(codeanalysis)* Compute a lower bound for type sizes - ([0aeb23d](https://github.com/baliestri/roxy-dots/commit/0aeb23d465533f1beee46a0580e28512adb84ce0))
- *(codeanalysis)* Report system contract errors - ([d874261](https://github.com/baliestri/roxy-dots/commit/d87426174e55c2bcbf5b2126c21284c8e415882a))
- *(codeanalysis)* Generate typed system runners - ([7845fda](https://github.com/baliestri/roxy-dots/commit/7845fda729267a563a49c1e768ce751386e43afe))
- *(codeanalysis)* Report component and module contract errors - ([26361b4](https://github.com/baliestri/roxy-dots/commit/26361b468a4fe4211fa73a4a9b5d336a7ec9d9d5))
- *(codeanalysis)* Generate module registration from declared components - ([bf7baf6](https://github.com/baliestri/roxy-dots/commit/bf7baf65d5022268c3a1eedb3d776e282b8aac7d))
- *(codefixes)* Fix how a resource parameter is passed - ([43d5434](https://github.com/baliestri/roxy-dots/commit/43d5434d7e0bf0c74083967665212667c3c77cf6))
- *(codefixes)* Fix parameter modifiers and redundant filters - ([d0387d4](https://github.com/baliestri/roxy-dots/commit/d0387d4ee18bb21d0764e91340d3e6abffe11496))
- *(codefixes)* Fix component, system and module declarations - ([87decf7](https://github.com/baliestri/roxy-dots/commit/87decf78c2af91072fa6907bea068c87890116e6))
- *(entities)* Add WorkerPool single-threaded runtime fallback - ([d5df529](https://github.com/baliestri/roxy-dots/commit/d5df529798be5564a350ac673286231dd0258dfe))
- *(entities)* Add WorldSnapshot binary serialization, restoration, and remapping - ([e13b95a](https://github.com/baliestri/roxy-dots/commit/e13b95aed8003b52929343281195e21495611808))
- *(entities)* Add SnapshotOptions, IEntityRemapper, and binary snapshot primitives - ([ffbc229](https://github.com/baliestri/roxy-dots/commit/ffbc229bc456170c215645483947713f6a4f859b))
- *(entities)* Add RuntimeBuilder.RegisterResource<T> and ResourceRegistry - ([4de2b43](https://github.com/baliestri/roxy-dots/commit/4de2b43cee5f2c865c45442b753457f63aa00bfa))
- *(entities)* Add NativeQueue<T> - ([de8917b](https://github.com/baliestri/roxy-dots/commit/de8917ba3eb2bac76a6c2d535589aeab115c65b2))
- *(entities)* Add NativeHashMap<TKey, TValue> - ([3c44e9b](https://github.com/baliestri/roxy-dots/commit/3c44e9b871db8686d622f89b60ee3be24a3e4dc7))
- *(entities)* Add NativeList<T> - ([6646fba](https://github.com/baliestri/roxy-dots/commit/6646fba96c45882e35644d17cc7afa71d5bb4558))
- *(entities)* Add NativeArray<T> and NativeMemoryHelper - ([c585775](https://github.com/baliestri/roxy-dots/commit/c5857753fbb67c10fa503bb9a2f1e6d77908ce0a))
- *(entities)* Expose public INativeAllocator, NativeAllocators, and ArenaAllocator - ([3a3fe14](https://github.com/baliestri/roxy-dots/commit/3a3fe14f2712e4864c877101a88514a6168f8a2c))
- *(entities)* Merge ecs-job-system into develop - ([a8cb365](https://github.com/baliestri/roxy-dots/commit/a8cb3655d440acc44486f1af8e943838ec383981))
- *(entities)* Add job Run and Schedule extension methods - ([4d1b705](https://github.com/baliestri/roxy-dots/commit/4d1b705ec9e411c445a397887e9706c23a2eeac4))
- *(entities)* Add JobScheduler and WorkerPool async job execution - ([b15b377](https://github.com/baliestri/roxy-dots/commit/b15b3777308538332f508af344139855049ae38c))
- *(entities)* Add typed job payload storage and runners - ([bb204fa](https://github.com/baliestri/roxy-dots/commit/bb204fac87784fb9563d9e3426aa99509abd7d1e))
- *(entities)* Add IJob contracts and JobHandle type - ([a56aae3](https://github.com/baliestri/roxy-dots/commit/a56aae3a644c2b872462764c17de702fe9721567))
- *(entities)* Run the batches of a concurrent group on the worker pool - ([4d58e00](https://github.com/baliestri/roxy-dots/commit/4d58e00260497cd0a3c78f0a72672b6738526492))
- *(entities)* Split a concurrent group into batches of systems that do not conflict - ([524c567](https://github.com/baliestri/roxy-dots/commit/524c567b7690833a395dc432adfd24a044adecdd))
- *(entities)* Let non-conflicting acquisitions of a World run at the same time - ([5015ab1](https://github.com/baliestri/roxy-dots/commit/5015ab183368d1c36339d9bcac37f0e9f9978dc6))
- *(entities)* Record commands from a parallel traversal in chunk order - ([cef05a7](https://github.com/baliestri/roxy-dots/commit/cef05a721dbe231d43623e9fb859b51773d00f29))
- *(entities)* Append a recorded segment of one command buffer to another - ([5e3a957](https://github.com/baliestri/roxy-dots/commit/5e3a95727c4e86f129d5862d28d87a02a64a9d07))
- *(entities)* Run the chunks of a query on the worker pool - ([2804fb2](https://github.com/baliestri/roxy-dots/commit/2804fb24d68f360ee9ee6ff90897d12b8b457c4c))
- *(entities)* Add a worker pool an application lends to a runtime - ([c151315](https://github.com/baliestri/roxy-dots/commit/c151315b9a28b5d6cd7e5567d4582bf8d47e1d24))
- *(entities)* Reject schedules whose order cannot be satisfied - ([c3ceb8a](https://github.com/baliestri/roxy-dots/commit/c3ceb8a94aa20ce7b308f38ef79dc12ff9fef77d))
- *(entities)* Order scheduled systems by declared constraints - ([bb1fd07](https://github.com/baliestri/roxy-dots/commit/bb1fd07d397c3df44036971e73f8e27754a4c134))
- *(entities)* Treat disabled components as absent in queries - ([a129ddc](https://github.com/baliestri/roxy-dots/commit/a129ddc531dfdc20a72f6b6d5995c32ae407ac68))
- *(entities)* Record enabling and disabling in command buffers - ([f40cfb0](https://github.com/baliestri/roxy-dots/commit/f40cfb0543a2451705d768bf48447a5bed5f4747))
- *(entities)* Enable and disable components without structural changes - ([7c2e7de](https://github.com/baliestri/roxy-dots/commit/7c2e7de9acebc7b39493b20f056be16e0fc42f0b))
- *(entities)* Filter queries by changed components - ([f9d6a2e](https://github.com/baliestri/roxy-dots/commit/f9d6a2ea23f9a8356a8e56d68f89af5874e503a1))
- *(entities)* Track a change version per chunk column - ([ac4a41f](https://github.com/baliestri/roxy-dots/commit/ac4a41f7d5c1e41119a8ac134f4454c2616cdf4e))
- *(entities)* Declare optional component access in queries - ([489ec54](https://github.com/baliestri/roxy-dots/commit/489ec54cd0b9c16c37562703e7f3d9177983f3f7))
- *(entities)* Run systems in ordered groups with a schedule - ([ec47471](https://github.com/baliestri/roxy-dots/commit/ec47471d39b378f1596a9d0a095a838a238714d5))
- *(entities)* Store one resource per type in a World - ([648f7e6](https://github.com/baliestri/roxy-dots/commit/648f7e6b7b9391d41d1d8a9b12e88b1b0c7dd6e6))
- *(entities)* Target deferred entities from recorded commands - ([b3732a8](https://github.com/baliestri/roxy-dots/commit/b3732a871cc22584ae6d75bdd63c8fb696b70964))
- *(entities)* Record entity creation in command buffers - ([e76b2b4](https://github.com/baliestri/roxy-dots/commit/e76b2b47a6042e051b0ad7b8434a97f18bae58dc))
- *(entities)* Add system and module declaration contracts - ([87ef5c6](https://github.com/baliestri/roxy-dots/commit/87ef5c667a28e0dc0a2375ae91b3b635c1340f85))
- *(entities)* Add typed query column handles - ([fab0d6f](https://github.com/baliestri/roxy-dots/commit/fab0d6f74d0122e9a496f0781ed9316cff6e85fb))
- *(entities)* Expose query and command counters - ([0b5ad6d](https://github.com/baliestri/roxy-dots/commit/0b5ad6de8d179e0f8f3e6fb001dc83d43a32a58f))
- *(entities)* Play commands with ordered failure reports - ([167064f](https://github.com/baliestri/roxy-dots/commit/167064f9433675c23720527ef3dd283f6ccc6893))
- *(entities)* Record owned world-bound commands - ([4e021dc](https://github.com/baliestri/roxy-dots/commit/4e021dcf8c17810c414a9e94c43a39d02b567cba))
- *(entities)* Enforce declared query write permissions - ([34fe69f](https://github.com/baliestri/roxy-dots/commit/34fe69fffff7fe669344a3350ab8e36c99b9adbc))
- *(entities)* Traverse prepared queries with read scopes - ([fb8506e](https://github.com/baliestri/roxy-dots/commit/fb8506ecc47221ac273efa99a8751be52275cc3d))
- *(entities)* Publish query bindings with archetypes - ([a82547e](https://github.com/baliestri/roxy-dots/commit/a82547eda02ab622c1ee32b9b0050116d5c3d81f))
- *(entities)* Define canonical query selection and access - ([0d7e22e](https://github.com/baliestri/roxy-dots/commit/0d7e22e1b89682c752aeb444602f818590b9f619))
- *(entities)* Migrate components with scoped typed access - ([10890ed](https://github.com/baliestri/roxy-dots/commit/10890ed851a4c5d854961786d13afc68852b5800))
- *(entities)* Create and destroy entities with dense storage - ([7c2877b](https://github.com/baliestri/roxy-dots/commit/7c2877b6205ec84c8849c5cd165828730ec4ca20))
- *(entities)* Own chunk payloads through world lifetimes - ([974826f](https://github.com/baliestri/roxy-dots/commit/974826fb94cd3fb2bc49597259c2c886961eed48))
- *(entities)* Cache canonical archetypes and transition plans - ([d3f8bca](https://github.com/baliestri/roxy-dots/commit/d3f8bcaabbf3e6a46a1b5b938ef6c8e94071408f))
- *(entities)* Add explicit native payload ownership - ([6fde1f5](https://github.com/baliestri/roxy-dots/commit/6fde1f56b5d36386e7414dd3b9bc78189e344cf8))
- *(entities)* Calculate checked aligned chunk layouts - ([aa5827e](https://github.com/baliestri/roxy-dots/commit/aa5827e190f2a3a0593c3730e55d68735e817fee))
- *(entities)* Enforce generational access leases - ([f7e97b0](https://github.com/baliestri/roxy-dots/commit/f7e97b04961ef0340d24aa1d72f0bdca4f70d0f2))
- *(entities)* Add paged entity slots and generation recycling - ([c4db725](https://github.com/baliestri/roxy-dots/commit/c4db72542e1b3b0ac05329513137acc2b30ec8a1))
- *(entities)* Add immutable typed component registries - ([cbab823](https://github.com/baliestri/roxy-dots/commit/cbab823b8b88cbe674fc214befc8abe59faeeb2b))
- *(entities)* Establish entity identity and native validation - ([7c91a31](https://github.com/baliestri/roxy-dots/commit/7c91a31e52f55b61627cae7f0b00ba505dd98ec2))

### 🐛 Bug Fixes

- *(entities)* Complete parallel jobs exactly once in JobScheduler - ([08769d2](https://github.com/baliestri/roxy-dots/commit/08769d255e6f697ad002886510e6745deeb820e9))
- *(entities)* Prune and compact stale parallel entries in JobScheduler ready queue - ([65acf75](https://github.com/baliestri/roxy-dots/commit/65acf75bb10d3d57e31dabb6dc037dab64b4eb30))
- *(entities)* Pre-allocate JobNode slots in JobScheduler - ([c995100](https://github.com/baliestri/roxy-dots/commit/c99510008bfa0b88e6994b5c7b49aba3d4c60087))
- *(entities)* Keep room for a whole parallel run in the caller's staging buffer - ([2e4d611](https://github.com/baliestri/roxy-dots/commit/2e4d6119ff0a5fbf6222a4eed0bc823a1f4fd3ec))

### 🚜 Refactor

- *(entities)* Give every parallel traversal a set of staging buffers of its own - ([d2cfe77](https://github.com/baliestri/roxy-dots/commit/d2cfe77ae5a2a36abc90030d75cadfaccfe67f4d))
- *(entities)* Stamp changes with the version of the acquisition that made them - ([878b49e](https://github.com/baliestri/roxy-dots/commit/878b49ecdbd883430587d6d5a172a88accd4f479))
- *(entities)* Share structural kernels with recorded operations - ([511b9ba](https://github.com/baliestri/roxy-dots/commit/511b9ba2d4ba1e83a53bdd6a0f6ff8c475a3e96b))
- *(entities)* Resolve inspection findings - ([7b9b4dc](https://github.com/baliestri/roxy-dots/commit/7b9b4dc0adecf413f8b7b77da5ba3dae375e47bf))

### 📚 Documentation

- *(contributing)* Document supported platforms and CI/CD workflows - ([4fd92e6](https://github.com/baliestri/roxy-dots/commit/4fd92e685c7b31cfa6dab8d823cbf7242ddb6780))
- *(contributing)* Document mise tasks and dotnet jb - ([cb31a88](https://github.com/baliestri/roxy-dots/commit/cb31a88e0a5a6d6062cccb2d923dc0b6f2cbf8f2))
- *(readme)* Document ARM64 and WebAssembly platform support - ([1f8ee74](https://github.com/baliestri/roxy-dots/commit/1f8ee74c38849053afd7ddc64b7e63df75499900))
- *(readme)* Document binary serialization and snapshots - ([8bdf3fa](https://github.com/baliestri/roxy-dots/commit/8bdf3fac8e4eaf0275c54789470650ec89a5436d))
- *(readme)* Record local Linux validation under WSL - ([5c86ba4](https://github.com/baliestri/roxy-dots/commit/5c86ba4952449a0a811306e0f984646f2a4f0a73))
- *(schedules)* Describe concurrent groups - ([cfe22b1](https://github.com/baliestri/roxy-dots/commit/cfe22b1c61ee521845660c5335c784e2362ce1d5))
- *(wiki)* Record the Rider check of the generator and code fixes - ([749ba39](https://github.com/baliestri/roxy-dots/commit/749ba39e10d1a48a187475f29f03a30a595b533b))
- *(wiki)* Document every diagnostic and link descriptors to its page - ([6b07d25](https://github.com/baliestri/roxy-dots/commit/6b07d25671600350ed544b3635a31eb12c3cca9a))
- Update README with jobs and native collections - ([571d16f](https://github.com/baliestri/roxy-dots/commit/571d16f38274c528d72a7c261384d979ae25e7f6))
- Require .NET SDK 10.0.405 - ([c8b6753](https://github.com/baliestri/roxy-dots/commit/c8b6753a8d34a7180f98e612a979fa23b13582d4))
- Require .NET SDK 10.0.404 - ([5c58112](https://github.com/baliestri/roxy-dots/commit/5c58112a5f927d3f8b57949d22c8ea1d6cf394a5))
- Describe recording commands from parallel systems - ([2a44836](https://github.com/baliestri/roxy-dots/commit/2a44836bcc0e3dc6ddc82b569abc3966c6b6d774))
- Describe parallel systems and the worker pool - ([eabe059](https://github.com/baliestri/roxy-dots/commit/eabe059aae9fb2b4ffc032def61dc17dc54fc6f5))
- Describe ordering scheduled systems - ([ee90432](https://github.com/baliestri/roxy-dots/commit/ee90432f29915e326564f5994ffb258ea4af0d09))
- Describe optional parameters, change filters and enableable components - ([a1681e7](https://github.com/baliestri/roxy-dots/commit/a1681e7bc09f7829ddd2cfa1a55eade66923023f))
- Describe system schedules - ([33757e2](https://github.com/baliestri/roxy-dots/commit/33757e27e688c79d5852c59f726b0fc06fc4272b))
- Describe deferred creation and World resources - ([da8316f](https://github.com/baliestri/roxy-dots/commit/da8316fe408d530668e59fd192ebce7044bd55bd))
- Describe warnings and code fixes - ([717d6f4](https://github.com/baliestri/roxy-dots/commit/717d6f43624a733c6401ea2456bffa4947b02742))
- Split documentation into readme, contributing guide and wiki - ([166d2f3](https://github.com/baliestri/roxy-dots/commit/166d2f3f301ece3d5cae2a5768b41db13d631c15))

### ⚡ Performance

- *(benchmarks)* Measure a concurrent group - ([9524376](https://github.com/baliestri/roxy-dots/commit/9524376a5f1123328188da700eaef93072bf33d9))
- *(benchmarks)* Measure commands recorded by a parallel runner - ([d1bc323](https://github.com/baliestri/roxy-dots/commit/d1bc32380c2e4cc33c71b2cc1a3c2c7eca117470))
- *(benchmarks)* Measure a parallel runner - ([07e531d](https://github.com/baliestri/roxy-dots/commit/07e531d18b10b8450d10f00a43a88c712d154392))
- *(entities)* Eliminate boxing and recycle completed job nodes - ([f93d374](https://github.com/baliestri/roxy-dots/commit/f93d3744655679e9e6e82c4c2bf4a2fc36913383))
- *(entities)* Keep the change version of an acquisition with its lease - ([7509bbd](https://github.com/baliestri/roxy-dots/commit/7509bbda7b32e042c875304fbbad45ac68445e24))
- *(entities)* Let workers look for more work before they block - ([d75a67a](https://github.com/baliestri/roxy-dots/commit/d75a67a19961aafe397e7051ee7495fe612d7bb6))
- *(entities)* Wake only the workers a traversal can keep busy - ([0103754](https://github.com/baliestri/roxy-dots/commit/010375497624348c1d5d2f7c0a822e326334014c))
- *(entities)* Benchmark change tracking, change filters and enableable components - ([a98f197](https://github.com/baliestri/roxy-dots/commit/a98f197ce26e52b8b43dcd41883df66bcc1d5407))
- *(entities)* Take the selected rows of a chunk once - ([2c4bbd4](https://github.com/baliestri/roxy-dots/commit/2c4bbd4fdd0199d1db07456dae7daaa2f1ff2c02))
- *(entities)* Benchmark schedules against manual runs - ([a48d847](https://github.com/baliestri/roxy-dots/commit/a48d8470d6363ae9af7613f0faaccf5c6b578d13))
- *(entities)* Benchmark deferred creation and resource runners - ([e6302dc](https://github.com/baliestri/roxy-dots/commit/e6302dcc6b7ed00dc96482e69b856e834c2370f2))
- *(entities)* Benchmark generated runners against queries - ([ce4e8bf](https://github.com/baliestri/roxy-dots/commit/ce4e8bfe1f7a536395fd19e64ada4a92958ff8cf))
- *(entities)* Benchmark prepared queries and command playback - ([0f72603](https://github.com/baliestri/roxy-dots/commit/0f726034f77f4fd2d0c934523418729ba1cbddd3))

### 🎨 Styling

- *(editorconfig)* Add naming rule for private static readonly fields - ([bd410dd](https://github.com/baliestri/roxy-dots/commit/bd410dd37380204cfed9ba535bf6a6cdba2916b8))
- Rename private static readonly fields to _camelCase - ([3f9ac26](https://github.com/baliestri/roxy-dots/commit/3f9ac262ddbc169a30b2ecbc59f85f375b7853ef))
- Update .editorconfig rules - ([54c77d0](https://github.com/baliestri/roxy-dots/commit/54c77d0ff69cbb16989ed69475f6614c3f084085))

### 🧪 Testing

- *(codeanalysis)* Follow the declared access in generated runner checks - ([0ec6ea9](https://github.com/baliestri/roxy-dots/commit/0ec6ea96e487f84c75a786e1ca821d1e9a49b735))
- *(codeanalysis)* Verify generator incrementality and determinism - ([9876350](https://github.com/baliestri/roxy-dots/commit/98763501b845ce64f85cfc9e200fea1938766447))
- *(entities)* Validate concurrent groups in the consumer smoke - ([5896a4c](https://github.com/baliestri/roxy-dots/commit/5896a4c326b4b99e9f79ea80bc599ff4d9e0406e))
- *(entities)* Validate parallel command recording in the consumer smoke - ([00e067a](https://github.com/baliestri/roxy-dots/commit/00e067a4ca78d8bce3673e7609c6a84ed57e34fd))
- *(entities)* Validate parallel systems in the consumer smoke - ([0b1c689](https://github.com/baliestri/roxy-dots/commit/0b1c689a9c6d4cb9d244fbef2af4ebb0b62e3a57))
- *(entities)* Validate ordered systems in the consumer smoke - ([209d5fd](https://github.com/baliestri/roxy-dots/commit/209d5fda459fee2e41992121affcdda0b625a115))
- *(entities)* Validate expressive queries in the consumer smoke - ([2718547](https://github.com/baliestri/roxy-dots/commit/2718547e0f3b24d918e9b780426e2315d34feacc))
- *(entities)* Validate schedules in the consumer smoke - ([81e9cd1](https://github.com/baliestri/roxy-dots/commit/81e9cd187c4a7ab0cbcc8fd96fcba7e475216272))
- *(entities)* Validate deferred creation and resources in the consumer smoke - ([922a8eb](https://github.com/baliestri/roxy-dots/commit/922a8ebdd98f30e8c563fc33d4d9a4ef88d51c3c))
- *(entities)* Validate generated consumer workflows - ([4af6066](https://github.com/baliestri/roxy-dots/commit/4af6066545cd7b0023ce288660d71af3fda97918))
- *(entities)* Validate query and command native workflows - ([bc18a23](https://github.com/baliestri/roxy-dots/commit/bc18a235b6a6d9c651932ded19f5ecc44788847e))
- *(entities)* Verify query and command failure invariants - ([cf2ca23](https://github.com/baliestri/roxy-dots/commit/cf2ca2393e108661e1419228579fa79c0e07dcf6))
- *(entities)* Validate native storage consumer workflows - ([7abaecd](https://github.com/baliestri/roxy-dots/commit/7abaecdd8cb47ad62e379b53e7e5c481b2d7e79b))
- *(entities)* Verify storage invariants and failure recovery - ([103fa47](https://github.com/baliestri/roxy-dots/commit/103fa477472338d51a00c4a883f829728f67fc1f))
- *(wasm)* Add WebAssembly smoke harness executed on Node.js - ([95f4412](https://github.com/baliestri/roxy-dots/commit/95f4412ece1f7c1cecee23891b0c19daa0eca2d6))
- Add zero-allocation and NativeAOT smoke tests for WorldSnapshot - ([28f447d](https://github.com/baliestri/roxy-dots/commit/28f447d2383bf0f041a16eddf48e344d61c79871))
- Add zero-allocation and NativeAOT smoke tests for native collections - ([b89b7b3](https://github.com/baliestri/roxy-dots/commit/b89b7b3eae88d93a725a61459fcad92195bd24c2))
- Add zero-allocation and NativeAOT smoke tests for Job API - ([c11efb6](https://github.com/baliestri/roxy-dots/commit/c11efb68c1f31781de1672099a628d163251359a))
- Disable intra-assembly test parallelization for allocation measurements - ([1976824](https://github.com/baliestri/roxy-dots/commit/1976824357514946804429b56264eefc2efd99c7))
- Retire the allocation context before every allocation measurement - ([042a48b](https://github.com/baliestri/roxy-dots/commit/042a48b35395adc00b0175688c9b2c3e2718966b))

### ⚙️ Miscellaneous Tasks

- *(changelog)* Add git-cliff configuration with typos preprocessing - ([949f531](https://github.com/baliestri/roxy-dots/commit/949f531ebde605d0b4782ea62d58875d98ba74ef))
- *(entities)* Apply cleanupcode formatting - ([d2e3bf0](https://github.com/baliestri/roxy-dots/commit/d2e3bf07a1833bdb0813ec3f6581c8c4ac1d4b34))
- *(entities)* Fix inspectcode nullability check in WorkerPool - ([4c9a55d](https://github.com/baliestri/roxy-dots/commit/4c9a55dfca58cbe59097e7d632df517818e2ee8d))
- *(entities)* Eliminate snapshot write enumerator boxing and inspectcode findings - ([bec9e2a](https://github.com/baliestri/roxy-dots/commit/bec9e2a3327b5957a64c70078531b7fcc9902d26))
- *(entities)* Apply inspectcode and cleanupcode formatting fixes - ([ce95c62](https://github.com/baliestri/roxy-dots/commit/ce95c6247e4cd2640dcaa21e2f09f1ec61536365))
- *(git)* Normalize .idea line endings to LF - ([1feb007](https://github.com/baliestri/roxy-dots/commit/1feb007043116b2e17f4e3979d847c7d3f5809a1))
- *(git)* Enforce LF line endings and binary rules in .gitattributes - ([c27bce1](https://github.com/baliestri/roxy-dots/commit/c27bce1cb61e71b607259c32d65179dc90c023cf))
- *(license)* Name the zlib/libpng license in headers and docs - ([7e24b04](https://github.com/baliestri/roxy-dots/commit/7e24b04459e3f5576e7d0790db53e242a8823a12))
- *(release)* Merge branch 'release/v1.0.0' into main - ([4a3f2e9](https://github.com/baliestri/roxy-dots/commit/4a3f2e9017bc104f0d71b5fa1eb2b9f8315f8e7e))
- *(release)* Stop fetch --prune from deleting origin branches - ([104a846](https://github.com/baliestri/roxy-dots/commit/104a846ea2f4885289c03d7f2e65a4b48dffe494))
- *(solution)* Include README.md in solution items - ([b0ff9c3](https://github.com/baliestri/roxy-dots/commit/b0ff9c378c1e528b3001980d59d4245b23415a13))
- *(tooling)* Limit inspectcode and cleanupcode to changed files - ([1f946a5](https://github.com/baliestri/roxy-dots/commit/1f946a518d79d7f869b968b190b57761c83c9ac3))
- *(tooling)* Run build before inspectcode with --no-build - ([8e585da](https://github.com/baliestri/roxy-dots/commit/8e585daea22aa427dabb8dcc0924f5bea67b6133))
- *(tooling)* Replace tools/dev.ps1 with mise.toml tasks - ([c781e0b](https://github.com/baliestri/roxy-dots/commit/c781e0b00317ce544fa4e64694097dc6d321eabb))
- *(tooling)* Add mise.toml and dotnet-tools.json manifest - ([4bda273](https://github.com/baliestri/roxy-dots/commit/4bda27389415897eb3f971cc015ea6a8daa6321b))
- *(tools)* Inspect before cleaning up and validate only what changed - ([839e897](https://github.com/baliestri/roxy-dots/commit/839e897d6d27209960fe747baf827d25b276e10e))
- *(tools)* Verify both analyzer assemblies in the package - ([66165dc](https://github.com/baliestri/roxy-dots/commit/66165dc78a0c678656fb4ea9ddd217e6bf8fda4a))
- *(tools)* Add pack verification task - ([d895182](https://github.com/baliestri/roxy-dots/commit/d8951827ceaed5c2b88a46358548327bde3b5a17))
- *(tools)* Detect vswhere before NativeAOT publish - ([90e93de](https://github.com/baliestri/roxy-dots/commit/90e93de2eb4cfc5e02e04c6f4931e7939fa7ba60))
- *(tools)* Add benchmark task to development script - ([4990762](https://github.com/baliestri/roxy-dots/commit/4990762159e32e0d789a8cb0ec6d489000d9d31e))
- *(tools)* Add development task script - ([9d006be](https://github.com/baliestri/roxy-dots/commit/9d006be427e8f03e0f9a838bef564f6459976a61))
- Cap every job at 30 minutes - ([13faa27](https://github.com/baliestri/roxy-dots/commit/13faa2769fed2c45649bfc73962107ea81db23f7))
- Add path-filtered CI and automated Git Flow NuGet release workflows - ([e0cfb34](https://github.com/baliestri/roxy-dots/commit/e0cfb34eb3fa84d37da6a5bcf881f35e891c5f70))
- Add ARM64 and WebAssembly tasks and workflow jobs - ([3c22385](https://github.com/baliestri/roxy-dots/commit/3c22385007b927e010ecd5abf4fa59877b90c232))

### Build

- *(codeanalysis)* Generate only the polyfills the analyzers use - ([eb0aa64](https://github.com/baliestri/roxy-dots/commit/eb0aa6412283a15c2f18b334cdc9db6924de65e4))
- *(deps)* Pin Microsoft.CodeAnalysis.CSharp* to 5.9.0 for SDK 10.0.405 - ([504c525](https://github.com/baliestri/roxy-dots/commit/504c5254a892ee53dbe19041726462237309dbc1))
- *(deps)* Update .NET SDK to 10.0.405 and NuGet packages - ([60e89e5](https://github.com/baliestri/roxy-dots/commit/60e89e5654a51b3b537202bfcc55dada0f6b8c93))
- *(entities)* Configure NuGet package metadata, symbols, and README - ([eccc00c](https://github.com/baliestri/roxy-dots/commit/eccc00cec1c9d2e21ade221071e3de4fa6939341))
- *(entities)* Ship the code fixes inside the runtime package - ([26ff80e](https://github.com/baliestri/roxy-dots/commit/26ff80ee2168edee798fda10b8f677f511547a2e))
- *(entities)* Ship the generator inside the runtime package - ([c9da440](https://github.com/baliestri/roxy-dots/commit/c9da440993dd658640b01d2584869067a1c938a0))
- *(smoke)* Add ARM64 RIDs and multithreading guard to AotSmoke - ([4cbdff2](https://github.com/baliestri/roxy-dots/commit/4cbdff207c585ad22cb86d9761a6d65fcbca49ff))
- *(versioning)* Support pre-1.0 Git tags and no-build NuGet packing - ([2de2317](https://github.com/baliestri/roxy-dots/commit/2de23170c54afe464f2ff93ea8d2e9f0fe4658b2))
- Add Git-based version metadata via source/Directory.Build.targets - ([de9295f](https://github.com/baliestri/roxy-dots/commit/de9295f49e213cc11918ecc5fe86381a1066d2d1))
- Move to .NET SDK 10.0.404 - ([e1697ad](https://github.com/baliestri/roxy-dots/commit/e1697ad3f3f77663a30bd120ae833c4c9185ee13))

## New Contributors ❤️

* @github-actions[bot] made their first contribution
* @baliestri made their first contribution

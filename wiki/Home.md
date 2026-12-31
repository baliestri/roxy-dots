# Roxy DOTS wiki

Reference documentation for the `Roxy.Entities` runtime. The [README](../README.md) explains what the project is
and where it is going; these pages describe how each part behaves today.

| Page                                                       | Covers                                                                                                        |
| ---------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------- |
| [Getting started](Getting-Started.md)                      | Requirements, referencing the runtime, and a first program                                                    |
| [Components and storage](Components-and-Storage.md)        | Components, tags, entities, blueprints, Worlds, access scopes, ownership                                      |
| [Buffers](Buffers.md)                                      | A list of elements per entity, inside the chunk or outside it                                                 |
| [Cleanup components](Cleanup-Components.md)                | Releasing what is outside the World when an entity is destroyed                                               |
| [Cloning](Cloning.md)                                      | Copies of an entity and of the ones that belong to it                                                         |
| [Queries](Queries.md)                                      | Prepared queries, permissions, chunk traversal, column handles, lookups                                       |
| [Command buffers](Command-Buffers.md)                      | Recording structural changes, including entity creation, and playing them back                                |
| [Resources](Resources.md)                                  | One value per type owned by a World, outside its entities                                                     |
| [Systems and modules](Systems-and-Modules.md)              | Generated system runners and generated registration                                                           |
| [Schedules](Schedules.md)                                  | Running systems in ordered groups, with declared order, concurrent groups, and commands played back per group |
| [Parallel systems](Parallel-Systems.md)                    | A worker pool, systems whose chunks run on several threads, and what they must not share                      |
| [Jobs](Jobs.md)                                            | Work scheduled on the worker pool apart from any World, with handles and dependencies                         |
| [Hierarchies](Hierarchies.md)                              | Entities that have a parent, move with it, and are destroyed with it, in a package of its own                 |
| [Native collections and allocators](Native-Collections.md) | Arrays, lists, hash maps, and queues in native memory, and the allocators behind them                         |
| [Snapshots](Snapshots.md)                                  | Saving a World to bytes and restoring it, including entities stored inside components                         |
| [Godot](Godot.md)                                          | Drawing crowds of entities in Godot C# projects through `MultiMesh`                                           |
| [Stride](Stride.md)                                        | Drawing crowds of entities in Stride projects through one instanced model                                     |
| [MonoGame and FNA](MonoGame.md)                            | Using the runtime directly in MonoGame and FNA games, in 2D and in 3D                                         |
| [Diagnostics](Diagnostics.md)                              | The `ROXY` errors, warnings, and automatic fixes, with a page per rule                                        |
| [Memory and observability](Memory-and-Observability.md)    | Chunk layout, allocation guarantees, statistics                                                               |
| [Benchmarks](Benchmarks.md)                                | What is measured and how to run it                                                                            |

To build, test, or change the project itself, see [CONTRIBUTING](../CONTRIBUTING.md).

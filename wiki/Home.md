# Roxy DOTS wiki

Reference documentation for the `Roxy.Entities` runtime. The [README](../README.md) explains what the project is
and where it is going; these pages describe how each part behaves today.

| Page | Covers |
| --- | --- |
| [Getting started](Getting-Started.md) | Requirements, referencing the runtime, and a first program |
| [Components and storage](Components-and-Storage.md) | Components, tags, entities, Worlds, access scopes, ownership |
| [Queries](Queries.md) | Prepared queries, permissions, chunk traversal, column handles |
| [Command buffers](Command-Buffers.md) | Recording structural changes and playing them back |
| [Systems and modules](Systems-and-Modules.md) | Generated system runners and generated registration |
| [Diagnostics](Diagnostics.md) | The `ROXY` errors, warnings, and automatic fixes, with a page per rule |
| [Memory and observability](Memory-and-Observability.md) | Chunk layout, allocation guarantees, statistics |
| [Benchmarks](Benchmarks.md) | What is measured and how to run it |

To build, test, or change the project itself, see [CONTRIBUTING](../CONTRIBUTING.md).

# Diagnostics

The analyzers ship with the generator and use the same classification, so a declaration the generator skips
always has a diagnostic explaining why.

- An **error** marks a declaration that cannot be generated or can never work. No code is generated for it.
- A **warning** marks a concrete risk or cost in a declaration that is still generated.
- A **suggestion** marks something harmless that can be simplified. It never fails a build, even when warnings
  are treated as errors.

Every identifier links to a page with the rule, an example that triggers it, the corrected example, and the
automatic fixes an IDE offers. The identifiers are stable: a rule keeps its number.

## Components, tags, and buffers

| ID                                  | Severity | Meaning                                                                                             |
| ----------------------------------- | -------- | --------------------------------------------------------------------------------------------------- |
| [ROXY0001](diagnostics/ROXY0001.md) | Error    | A type does not implement the interface of its marker: `IComponent` or `IBufferElement`             |
| [ROXY0002](diagnostics/ROXY0002.md) | Error    | A struct implements `IComponent` or `IBufferElement` without a marker                               |
| [ROXY0003](diagnostics/ROXY0003.md) | Error    | More than one of `[Component]`, `[Tag]`, and `[BufferElement]` on the same type                     |
| [ROXY0004](diagnostics/ROXY0004.md) | Error    | A component or buffer element is not unmanaged                                                      |
| [ROXY0005](diagnostics/ROXY0005.md) | Error    | A tag declares instance fields, including auto-property backing fields                              |
| [ROXY0006](diagnostics/ROXY0006.md) | Error    | A component, tag, or listed resource is not accessible to the assembly's module                     |
| [ROXY0007](diagnostics/ROXY0007.md) | Error    | A component, or a buffer with its inline elements, is too large to fit in a chunk                   |
| [ROXY0008](diagnostics/ROXY0008.md) | Warning  | A component or resource holds an `Entity` that snapshots do not map                                 |
| [ROXY0009](diagnostics/ROXY0009.md) | Error    | A `[FormerName]` is on a struct that the module cannot use for older snapshots                      |
| [ROXY0010](diagnostics/ROXY0010.md) | Warning  | A struct implements `IMigratesTo<T>` without `[FormerName]`, so the module ignores it               |
| [ROXY0011](diagnostics/ROXY0011.md) | Error    | A buffer element has the marker of a component, can be disabled, or has a negative `InlineCapacity` |
| [ROXY0012](diagnostics/ROXY0012.md) | Error    | A cleanup component can also be disabled                                                            |

## Systems

| ID                                  | Severity   | Meaning                                                                                                    |
| ----------------------------------- | ---------- | ---------------------------------------------------------------------------------------------------------- |
| [ROXY0101](diagnostics/ROXY0101.md) | Error      | A system does not have the required shape                                                                  |
| [ROXY0102](diagnostics/ROXY0102.md) | Error      | A system declares no `Execute`, or more than one                                                           |
| [ROXY0103](diagnostics/ROXY0103.md) | Error      | `Execute` is static, generic, asynchronous, or does not return `void`                                      |
| [ROXY0104](diagnostics/ROXY0104.md) | Error      | A component is passed by value                                                                             |
| [ROXY0105](diagnostics/ROXY0105.md) | Error      | The same component is used by more than one column, optional parameter, or buffer, or by two equal lookups |
| [ROXY0106](diagnostics/ROXY0106.md) | Error      | A tag is used as a data parameter, or in a `WriteLookup<T>`                                                |
| [ROXY0107](diagnostics/ROXY0107.md) | Error      | The component of a column, optional parameter, or buffer is also excluded with `[WithNone]`                |
| [ROXY0108](diagnostics/ROXY0108.md) | Error      | An `[Input]` is not passed by `in`, is not unmanaged, or is less accessible than the system                |
| [ROXY0109](diagnostics/ROXY0109.md) | Error      | A parameter is not supported, such as `World`, `ref Entity`, or a second `Entity`                          |
| [ROXY0110](diagnostics/ROXY0110.md) | Warning    | `Execute` changes entities or resources of a World directly                                                |
| [ROXY0111](diagnostics/ROXY0111.md) | Warning    | An `[Input]` is larger than 1,024 bytes                                                                    |
| [ROXY0112](diagnostics/ROXY0112.md) | Suggestion | A `[WithAll]` repeats a column or a buffer of `Execute`                                                    |
| [ROXY0113](diagnostics/ROXY0113.md) | Error      | A `[Resource]` is not passed by `in` or `ref`, is not unmanaged, or is also an `[Input]`                   |
| [ROXY0114](diagnostics/ROXY0114.md) | Error      | The same resource type is used by more than one parameter                                                  |
| [ROXY0115](diagnostics/ROXY0115.md) | Error      | A `CommandBuffer` parameter is not passed by value, or there is more than one                              |
| [ROXY0116](diagnostics/ROXY0116.md) | Error      | An optional component, buffer, or lookup parameter is not passed by value                                  |
| [ROXY0117](diagnostics/ROXY0117.md) | Error      | A `[WithChanged<T>]` names a tag that cannot be disabled, or a component excluded with `[WithNone]`        |
| [ROXY0118](diagnostics/ROXY0118.md) | Error      | A `[RunBefore<T>]` or `[RunAfter<T>]` names the system it is on                                            |
| [ROXY0119](diagnostics/ROXY0119.md) | Error      | A system declares that it runs both before and after the same system                                       |
| [ROXY0120](diagnostics/ROXY0120.md) | Suggestion | The same order constraint is repeated on a system                                                          |
| [ROXY0121](diagnostics/ROXY0121.md) | Warning    | An order constraint is where no schedule will ever use it                                                  |
| [ROXY0122](diagnostics/ROXY0122.md) | Error      | A `[Parallel]` system takes a `[Resource]` by `ref`                                                        |
| [ROXY0124](diagnostics/ROXY0124.md) | Warning    | A `[Parallel]` system holds a reference, which every thread shares                                         |
| [ROXY0125](diagnostics/ROXY0125.md) | Warning    | `[Parallel]` on a type that is not a system                                                                |
| [ROXY0126](diagnostics/ROXY0126.md) | Error      | A lookup shares its component with another use in the system, and one of them writes it                    |
| [ROXY0127](diagnostics/ROXY0127.md) | Error      | A `[Parallel]` system takes a `WriteLookup<T>` or a `WriteBufferLookup<T>`                                 |
| [ROXY0128](diagnostics/ROXY0128.md) | Error      | An attribute of a system names a `file` type, which its runner cannot name                                 |
| [ROXY0129](diagnostics/ROXY0129.md) | Error      | A buffer element is taken as if it were a component                                                        |

ROXY0123 is retired and its number is not reused. It rejected a `CommandBuffer` in a `[Parallel]` system, which
is now [supported](Parallel-Systems.md).

Every invalid parameter of an `Execute` is reported, not only the first. A system whose signature uses an
invalid component reports only the component's error. Warnings and suggestions are only reported for a system
that has no errors.

## Modules

| ID                                  | Severity | Meaning                                                                                                             |
| ----------------------------------- | -------- | ------------------------------------------------------------------------------------------------------------------- |
| [ROXY0201](diagnostics/ROXY0201.md) | Error    | A module is not a non-generic, top-level partial struct, or is a `file` type                                        |
| [ROXY0202](diagnostics/ROXY0202.md) | Error    | An assembly declares more than one module                                                                           |
| [ROXY0203](diagnostics/ROXY0203.md) | Error    | `[Registers<T>]`, `[RegistersResource<T>]`, `[DropsComponent]`, or `[DropsResource]` on a type that is not a module |

## Automatic fixes

A fix only changes a declaration: modifiers, the base list, attributes, or a parameter modifier. It never
rewrites a method body. These rules have one:
[ROXY0001](diagnostics/ROXY0001.md), [ROXY0002](diagnostics/ROXY0002.md), [ROXY0101](diagnostics/ROXY0101.md),
[ROXY0104](diagnostics/ROXY0104.md), [ROXY0108](diagnostics/ROXY0108.md), [ROXY0112](diagnostics/ROXY0112.md),
[ROXY0113](diagnostics/ROXY0113.md), [ROXY0118](diagnostics/ROXY0118.md), [ROXY0120](diagnostics/ROXY0120.md),
[ROXY0125](diagnostics/ROXY0125.md) and [ROXY0201](diagnostics/ROXY0201.md). The other rules depend on a design decision, and each page says which.

## What is not diagnosed

- Whatever the compiler already rejects, such as `[Component]` on a class or a non-component type argument in
  a filter.
- What cannot be proven at compile time. A system that uses a component the runtime never registered fails in
  `Prepare`. A structural change that `Execute` makes through another method fails at run time because access
  is exclusive.
- Thread safety, aliasing, and pointer lifetimes. The analyzers check declarations, not what a method body
  does with the memory it is given. For a `[Parallel]` system they report what its declaration shows to be
  shared between threads, and nothing about static state or what `Execute` reaches through other calls.

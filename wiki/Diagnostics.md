# Diagnostics

The analyzers ship with the generator and use the same classification, so a declaration the generator skips
always has a diagnostic explaining why. Every rule is an error: an invalid declaration is reported and no code
is generated for it. The identifiers are stable.

## Components and tags

| ID | Meaning |
| --- | --- |
| ROXY0001 | `[Component]` or `[Tag]` on a type that does not implement `IComponent` |
| ROXY0002 | A struct implements `IComponent` without `[Component]` or `[Tag]` |
| ROXY0003 | `[Component]` and `[Tag]` on the same type |
| ROXY0004 | A component is not unmanaged |
| ROXY0005 | A tag declares instance fields, including auto-property backing fields |
| ROXY0006 | A component or tag is not accessible to the assembly's module |

`ROXY0006` is only reported when the assembly declares a module: without one, a private component registered
by hand is legitimate.

## Systems

| ID | Meaning |
| --- | --- |
| ROXY0101 | A system does not have the required shape |
| ROXY0102 | A system declares no `Execute`, or more than one |
| ROXY0103 | `Execute` is static, generic, asynchronous, or does not return `void` |
| ROXY0104 | A component is passed by value |
| ROXY0105 | The same component is used by more than one column |
| ROXY0106 | A tag is used as a data parameter |
| ROXY0107 | A column's component is also excluded with `[WithNone]` |
| ROXY0108 | An `[Input]` is not passed by `in` or is not unmanaged |
| ROXY0109 | A parameter is not supported, such as `World`, `ref Entity`, or a second `Entity` |

Every invalid parameter of an `Execute` is reported, not only the first. A system whose signature uses an
invalid component reports only the component's error.

## Modules

| ID | Meaning |
| --- | --- |
| ROXY0201 | A module is not a non-generic, top-level partial struct |
| ROXY0202 | An assembly declares more than one module |
| ROXY0203 | `[Registers<T>]` on a type that is not a module |

## What is not diagnosed

- Whatever the compiler already rejects, such as `[Component]` on a class or a non-component type argument in
  a filter.
- What cannot be proven at compile time. A system that uses a component the runtime never registered fails in
  `Prepare`; a structural change made inside `Execute` fails at run time because access is exclusive.
- There are no warnings and no code fixes yet.

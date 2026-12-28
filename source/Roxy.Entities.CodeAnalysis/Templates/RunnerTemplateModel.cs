// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using Roxy.Entities.CodeAnalysis.Models;
using Scriban.Runtime;

namespace Roxy.Entities.CodeAnalysis.Templates;

/// <summary>
///   Turns a system model into the flat, preformatted values the runner template substitutes, so the template needs
///   no logic of its own. Generated locals use a double underscore prefix to stay clear of user parameter names.
/// </summary>
internal static class RunnerTemplateModel {
  internal static ScriptObject Create(SystemModel system) {
    var signature = new Signature();
    var names = new HashSet<string>(StringComparer.Ordinal);
    foreach (var parameter in system.Parameters) {
      names.Add(parameter.Name);
      signature.Add(parameter);
    }

    AddFilters(system, signature.BuilderCalls);
    // The system instance parameter must not collide with a parameter of Execute that Run repeats.
    var systemParameter = "system";
    while (names.Contains(systemParameter)) systemParameter += "_";
    var model = TemplateRenderer.CreateObject();
    model.SetValue("namespace", system.Namespace, true);
    model.SetValue("containers", ToArray(system.Containers), true);
    model.SetValue("keyword", system.Keyword, true);
    model.SetValue("name", system.Name, true);
    model.SetValue("system_parameter", systemParameter, true);
    model.SetValue("row_filter", system.RowFilter, true);
    // What the system declares about its place in a group, as the calls its order declaration makes.
    var orderCalls = new ScriptArray();
    foreach (var type in system.RunAfter) orderCalls.Add("After<" + type + ">");
    foreach (var type in system.RunBefore) orderCalls.Add("Before<" + type + ">");
    model.SetValue("order_calls", orderCalls, true);
    model.SetValue("declares_order", orderCalls.Count != 0, true);
    // A change filter reads the versions of its component, so it counts as a read of it.
    foreach (var type in system.Changed) signature.DeclareRead(type);
    signature.WriteTo(model);
    // A parallel run shares one work object between threads, holding copies of what Execute receives besides
    // its row. A system that would need a reference into the World, or a buffer, is rejected before it gets here.
    model.SetValue("parallel", system.Parallel, true);
    return model;
  }

  private static void AddFilters(SystemModel system, ScriptArray builderCalls) {
    foreach (var type in system.All) builderCalls.Add("All<" + type + ">");
    foreach (var type in system.Any) builderCalls.Add("Any<" + type + ">");
    foreach (var type in system.None) builderCalls.Add("None<" + type + ">");
    foreach (var type in system.Changed) builderCalls.Add("Changed<" + type + ">");
  }

  private static ScriptArray ToArray(EquatableArray<string> values) {
    var array = new ScriptArray();
    foreach (var value in values) array.Add(value);
    return array;
  }

  // A buffer is a column with another handle and another accessor. What the chunk hands out for a row is a reference
  // to its buffer already, so it is passed by value.
  private static string AddColumn(ParameterModel parameter, ScriptArray columns, ScriptArray builderCalls) {
    var write = WritesColumn(parameter.Kind);
    var buffer = parameter.Kind is ParameterKind.ReadBuffer or ParameterKind.WriteBuffer;
    var optional = parameter.Kind is ParameterKind.OptionalRead or ParameterKind.OptionalWrite;
    var index = columns.Count.ToString(CultureInfo.InvariantCulture);
    var accessor = write ? "Write" : "Read";
    var column = TemplateRenderer.CreateObject();
    column.SetValue("index", index, true);
    column.SetValue("type", parameter.TypeName, true);
    column.SetValue("accessor", buffer ? accessor + "Buffers" : accessor, true);
    column.SetValue("local", buffer ? "__buffers" : "__span", true);
    column.SetValue("handle", buffer ? "QueryBuffers" : "QueryColumn", true);
    column.SetValue("resolver", buffer ? "Buffers" : "Column", true);
    column.SetValue("optional", optional, true);
    column.SetValue("enableable", optional && parameter.Enableable, true);
    columns.Add(column);
    builderCalls.Add((optional ? "Optional" : string.Empty) + accessor + "<" + parameter.TypeName + ">");
    if (buffer) {
      return "__buffers" + index + "[__row]";
    }

    var element = (write ? "ref __span" : "in __span") + index + "[__row]";
    if (!optional) {
      return element;
    }

    // Whether the chunk has the column is decided once per chunk; the row only wraps the element or nothing. A
    // component that can be disabled also has no value in the rows where it is disabled, and the rows in which it
    // is enabled are taken once per chunk too.
    var has = "__has" + index + (parameter.Enableable
      ? " && __enabled" + index + ".Contains(__row)"
      : string.Empty);
    return has + " ? new global::Roxy.Entities.Optional" + accessor + "<" + parameter.TypeName + ">(" + element +
           ") : default";
  }

  // The chunk hands the lookup out, once: it cannot be a field of what the threads of a parallel run share.
  private static string AddLookup(ParameterModel parameter, ScriptArray lookups, ScriptArray builderCalls) {
    var access = WritesLookup(parameter.Kind) ? "Write" : "Read";
    var resolver = parameter.Kind is ParameterKind.ReadBufferLookup or ParameterKind.WriteBufferLookup
      ? "BufferLookup"
      : "Lookup";
    var index = lookups.Count.ToString(CultureInfo.InvariantCulture);
    var lookup = TemplateRenderer.CreateObject();
    lookup.SetValue("index", index, true);
    lookup.SetValue("type", parameter.TypeName, true);
    lookup.SetValue("accessor", access + resolver, true);
    lookup.SetValue("handle", "Query" + resolver, true);
    lookup.SetValue("resolver", resolver, true);
    lookups.Add(lookup);
    builderCalls.Add(access + "Lookup<" + parameter.TypeName + ">");
    return "__lookup" + index;
  }

  private static bool WritesColumn(ParameterKind kind)
    => kind is ParameterKind.WriteColumn or ParameterKind.OptionalWrite or ParameterKind.WriteBuffer;

  private static bool WritesLookup(ParameterKind kind)
    => kind is ParameterKind.WriteLookup or ParameterKind.WriteBufferLookup;

  private static string AddInput(ParameterModel parameter, ScriptArray inputs) {
    var index = inputs.Count.ToString(CultureInfo.InvariantCulture);
    var input = TemplateRenderer.CreateObject();
    input.SetValue("index", index, true);
    input.SetValue("type", parameter.TypeName, true);
    input.SetValue("name", parameter.Name, true);
    inputs.Add(input);
    return "in __input" + index;
  }

  // The local is a reference into the World, resolved once per run, so every row sees the same resource.
  private static string AddResource(ParameterModel parameter, ScriptArray resources) {
    var write = parameter.Kind == ParameterKind.WriteResource;
    var index = resources.Count.ToString(CultureInfo.InvariantCulture);
    var resource = TemplateRenderer.CreateObject();
    resource.SetValue("index", index, true);
    resource.SetValue("type", parameter.TypeName, true);
    resource.SetValue("declaration", write ? "ref var" : "ref readonly var", true);
    resource.SetValue("write", write, true);
    resources.Add(resource);
    return (write ? "ref __resource" : "in __resource") + index;
  }

  /// <summary>What the parameters of one Execute contribute to its runner, gathered in declaration order.</summary>
  private sealed class Signature {
    // What a schedule is told the system reads and writes, as calls on the access it declares into.
    private readonly ScriptArray _accessCalls = [];
    private readonly HashSet<string> _accessed = new(StringComparer.Ordinal);
    private readonly List<string> _arguments = [];
    private readonly ScriptArray _columns = [];
    private readonly ScriptArray _inputs = [];
    private readonly ScriptArray _lookups = [];
    private readonly ScriptArray _resources = [];
    private string _commandsName = string.Empty;
    private bool _wantsEntity;
    private bool _writes;

    internal ScriptArray BuilderCalls { get; } = [];

    internal void Add(ParameterModel parameter) {
      switch (parameter.Kind) {
        case ParameterKind.Entity or ParameterKind.EntityByReference:
          _wantsEntity = true;
          _arguments.Add(parameter.Kind == ParameterKind.Entity ? "__entities[__row]" : "in __entities[__row]");
          break;
        case ParameterKind.WriteColumn or ParameterKind.ReadColumn or ParameterKind.OptionalRead
          or ParameterKind.OptionalWrite or ParameterKind.ReadBuffer or ParameterKind.WriteBuffer:
          var writesColumn = WritesColumn(parameter.Kind);
          _writes |= writesColumn;
          Declare(writesColumn ? "Write" : "Read", parameter.TypeName);
          _arguments.Add(AddColumn(parameter, _columns, BuilderCalls));
          break;
        case ParameterKind.ReadLookup or ParameterKind.WriteLookup or ParameterKind.ReadBufferLookup
          or ParameterKind.WriteBufferLookup:
          var writesLookup = WritesLookup(parameter.Kind);
          _writes |= writesLookup;
          Declare(writesLookup ? "Write" : "Read", parameter.TypeName);
          _arguments.Add(AddLookup(parameter, _lookups, BuilderCalls));
          break;
        case ParameterKind.Input:
          _arguments.Add(AddInput(parameter, _inputs));
          break;
        case ParameterKind.Commands:
          // Passed through as it was given to Run; it is no part of the query and changes no access.
          _commandsName = parameter.Name;
          _arguments.Add("@" + parameter.Name);
          break;
        case ParameterKind.ReadResource or ParameterKind.WriteResource:
          // Writing a resource needs a write scope, like writing a column.
          _writes |= parameter.Kind == ParameterKind.WriteResource;
          Declare(parameter.Kind == ParameterKind.WriteResource ? "WriteResource" : "ReadResource",
            parameter.TypeName);
          _arguments.Add(AddResource(parameter, _resources));
          break;
        default:
          throw new InvalidOperationException("Unknown parameter kind.");
      }
    }

    /// <summary>Declares a read of a component no parameter already declared, such as one a change filter watches.</summary>
    internal void DeclareRead(string type) {
      if (!_accessed.Contains("Read<" + type + ">") &&
          !_accessed.Contains("Write<" + type + ">")) {
        Declare("Read", type);
      }
    }

    internal void WriteTo(ScriptObject model) {
      // Through a write scope, Resource borrows for writing; a resource that is only read is borrowed with
      // ReadResource, so systems that only read it may run at the same time.
      foreach (var resource in _resources)
        if (resource is ScriptObject declared) {
          var write = declared["write"] is true;
          declared.SetValue("accessor", _writes && !write ? "ReadResource" : "Resource", true);
        }

      model.SetValue("access_calls", _accessCalls, true);
      model.SetValue("columns", _columns, true);
      model.SetValue("lookups", _lookups, true);
      model.SetValue("inputs", _inputs, true);
      model.SetValue("resources", _resources, true);
      model.SetValue("builder_calls", BuilderCalls, true);
      model.SetValue("scope_method", _writes ? "Write" : "Read", true);
      model.SetValue("wants_entity", _wantsEntity, true);
      model.SetValue("wants_commands", _commandsName.Length != 0, true);
      model.SetValue("commands_name", _commandsName, true);
      // A schedule has no caller to supply per-run inputs, so only a system without them can be scheduled.
      model.SetValue("schedulable", _inputs.Count == 0, true);
      model.SetValue("arguments", string.Join(", ", _arguments), true);
    }

    private void Declare(string method, string type) {
      var call = method + "<" + type + ">";
      if (_accessed.Add(call)) {
        _accessCalls.Add(call);
      }
    }
  }
}

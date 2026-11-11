// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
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
    var columns = new ScriptArray();
    var inputs = new ScriptArray();
    var resources = new ScriptArray();
    var builderCalls = new ScriptArray();
    var arguments = new List<string>();
    var names = new HashSet<string>(StringComparer.Ordinal);
    var wantsEntity = false;
    var writes = false;
    foreach (var parameter in system.Parameters) {
      names.Add(parameter.Name);
      switch (parameter.Kind) {
        case ParameterKind.Entity or ParameterKind.EntityByReference:
          wantsEntity = true;
          arguments.Add(parameter.Kind == ParameterKind.Entity ? "__entities[__row]" : "in __entities[__row]");
          break;
        case ParameterKind.WriteColumn or ParameterKind.ReadColumn:
          writes |= parameter.Kind == ParameterKind.WriteColumn;
          arguments.Add(AddColumn(parameter, columns, builderCalls));
          break;
        case ParameterKind.Input:
          arguments.Add(AddInput(parameter, inputs));
          break;
        case ParameterKind.ReadResource or ParameterKind.WriteResource:
          // Writing a resource needs exclusive access, like writing a column.
          writes |= parameter.Kind == ParameterKind.WriteResource;
          arguments.Add(AddResource(parameter, resources));
          break;
        default:
          throw new InvalidOperationException("Unknown parameter kind.");
      }
    }

    AddFilters(system, builderCalls);
    // The system instance parameter must not collide with an input parameter name.
    var systemParameter = "system";
    while (names.Contains(systemParameter)) systemParameter += "_";
    var model = TemplateRenderer.CreateObject();
    model.SetValue("namespace", system.Namespace, true);
    model.SetValue("containers", ToArray(system.Containers), true);
    model.SetValue("name", system.Name, true);
    model.SetValue("columns", columns, true);
    model.SetValue("inputs", inputs, true);
    model.SetValue("resources", resources, true);
    model.SetValue("builder_calls", builderCalls, true);
    model.SetValue("scope_method", writes ? "Write" : "Read", true);
    model.SetValue("wants_entity", wantsEntity, true);
    model.SetValue("arguments", string.Join(", ", arguments), true);
    model.SetValue("system_parameter", systemParameter, true);
    return model;
  }

  private static void AddFilters(SystemModel system, ScriptArray builderCalls) {
    foreach (var type in system.All) builderCalls.Add("All<" + type + ">");
    foreach (var type in system.Any) builderCalls.Add("Any<" + type + ">");
    foreach (var type in system.None) builderCalls.Add("None<" + type + ">");
  }

  private static ScriptArray ToArray(EquatableArray<string> values) {
    var array = new ScriptArray();
    foreach (var value in values) array.Add(value);
    return array;
  }

  private static string AddColumn(ParameterModel parameter, ScriptArray columns, ScriptArray builderCalls) {
    var write = parameter.Kind == ParameterKind.WriteColumn;
    var index = columns.Count.ToString(CultureInfo.InvariantCulture);
    var column = TemplateRenderer.CreateObject();
    column.SetValue("index", index, true);
    column.SetValue("type", parameter.TypeName, true);
    column.SetValue("accessor", write ? "Write" : "Read", true);
    columns.Add(column);
    builderCalls.Add((write ? "Write<" : "Read<") + parameter.TypeName + ">");
    return (write ? "ref __span" : "in __span") + index + "[__row]";
  }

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
    resources.Add(resource);
    return (write ? "ref __resource" : "in __resource") + index;
  }
}

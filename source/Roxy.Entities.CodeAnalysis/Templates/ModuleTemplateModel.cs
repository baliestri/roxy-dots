// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using System.Globalization;
using Roxy.Entities.CodeAnalysis.Models;
using Scriban.Runtime;

namespace Roxy.Entities.CodeAnalysis.Templates;

/// <summary>Flattens a module and everything it registers into the variables of the module template.</summary>
internal static class ModuleTemplateModel {
  internal static ScriptObject Create(ModuleModel module, IEnumerable<ComponentModel> components,
    IEnumerable<FormerNameModel> localNames) {
    var registrations = new ScriptArray();
    var mappers = new ScriptArray();
    foreach (var item in components)
      registrations.Add(Registration(MethodOf(item), item.TypeName, "\"" + item.DisplayName + "\"", item.LayoutHash,
        item.References, mappers, item.InlineCapacity));

    foreach (var item in module.Resources.OrderBy(static resource => resource.TypeName, StringComparer.Ordinal)
               .ThenBy(static resource => resource.DisplayName, StringComparer.Ordinal))
      registrations.Add(Registration("RegisterResource", item.TypeName, item.DisplayName, item.LayoutHash,
        item.References, mappers));

    var model = TemplateRenderer.CreateObject();
    model.SetValue("namespace", module.Namespace, true);
    model.SetValue("keyword", module.Keyword, true);
    model.SetValue("name", module.Name, true);
    model.SetValue("registrations", registrations, true);
    model.SetValue("mappers", mappers, true);
    model.SetValue("former_names", FormerNames(module.FormerNames.Concat(localNames)), true);
    return model;
  }

  private static string MethodOf(ComponentModel component)
    => component.IsTag ? "RegisterTag" : component.IsBuffer ? "RegisterBuffer" : "RegisterComponent";

  // A type listed on the module can also be found on its own, and a partial one is found once per declaration.
  private static ScriptArray FormerNames(IEnumerable<FormerNameModel> names) {
    var calls = new ScriptArray();
    foreach (var item in names.Distinct().OrderBy(static name => name.Method, StringComparer.Ordinal)
               .ThenBy(static name => name.Types, StringComparer.Ordinal)
               .ThenBy(static name => name.DisplayName, StringComparer.Ordinal)
               .ThenBy(static name => name.WithoutHash)) {
      var call = TemplateRenderer.CreateObject();
      call.SetValue("method", item.Method, true);
      call.SetValue("types", item.Types, true);
      call.SetValue("display_name", item.DisplayName, true);
      call.SetValue("layout_hash", Literal(item.LayoutHash), true);
      call.SetValue("without_hash", item.WithoutHash, true);
      calls.Add(call);
    }

    return calls;
  }

  private static string Literal(ulong layoutHash)
    => layoutHash == 0 ? string.Empty : "0x" + layoutHash.ToString("X16", CultureInfo.InvariantCulture) + "UL";

  private static ScriptObject Registration(string method, string type, string displayName, ulong layoutHash,
    ReferenceModel references, ScriptArray mappers, int? inlineCapacity = null) {
    var mapper = string.Empty;
    if (references.Statements.Count != 0) {
      mapper = "EntityReferences" + mappers.Count.ToString(CultureInfo.InvariantCulture);
      mappers.Add(Mapper(mapper, type, references));
    }

    var entry = TemplateRenderer.CreateObject();
    entry.SetValue("method", method, true);
    entry.SetValue("type", type, true);
    entry.SetValue("display_name", displayName, true);
    entry.SetValue("layout_hash", Literal(layoutHash), true);
    entry.SetValue("inline_capacity", inlineCapacity?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, true);
    entry.SetValue("mapper", mapper, true);
    return entry;
  }

  private static ScriptObject Mapper(string name, string type, ReferenceModel references) {
    var mapper = TemplateRenderer.CreateObject();
    mapper.SetValue("name", name, true);
    mapper.SetValue("type", type, true);
    mapper.SetValue("accessors", Lines(references.Accessors), true);
    mapper.SetValue("statements", Lines(references.Statements), true);
    return mapper;
  }

  private static ScriptArray Lines(EquatableArray<string> lines) {
    var result = new ScriptArray();
    foreach (var line in lines) result.Add(line);
    return result;
  }
}

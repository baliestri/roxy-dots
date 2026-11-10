// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.CodeAnalysis.Classification;

/// <summary>Public diagnostic identifiers. They are part of the diagnostic API and are never renumbered.</summary>
internal static class DiagnosticIds {
  internal const string MISSING_COMPONENT_INTERFACE = "ROXY0001";
  internal const string MISSING_MARKER = "ROXY0002";
  internal const string CONTRADICTORY_MARKERS = "ROXY0003";
  internal const string MANAGED_COMPONENT = "ROXY0004";
  internal const string TAG_WITH_FIELDS = "ROXY0005";
  internal const string INACCESSIBLE_COMPONENT = "ROXY0006";
  internal const string INVALID_MODULE_SHAPE = "ROXY0201";
  internal const string MULTIPLE_MODULES = "ROXY0202";
  internal const string REGISTERS_WITHOUT_MODULE = "ROXY0203";
}

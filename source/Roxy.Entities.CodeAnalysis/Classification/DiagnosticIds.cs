// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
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
  internal const string OVERSIZED_COMPONENT = "ROXY0007";
  internal const string UNMAPPED_REFERENCE = "ROXY0008";
  internal const string UNUSABLE_FORMER_NAME = "ROXY0009";
  internal const string MISSING_FORMER_NAME = "ROXY0010";
  internal const string INVALID_BUFFER_ELEMENT = "ROXY0011";
  internal const string ENABLEABLE_CLEANUP = "ROXY0012";
  internal const string INVALID_SYSTEM_SHAPE = "ROXY0101";
  internal const string EXECUTE_COUNT = "ROXY0102";
  internal const string INVALID_EXECUTE_SHAPE = "ROXY0103";
  internal const string COMPONENT_BY_VALUE = "ROXY0104";
  internal const string DUPLICATE_COMPONENT = "ROXY0105";
  internal const string TAG_AS_DATA = "ROXY0106";
  internal const string EXCLUDED_COMPONENT = "ROXY0107";
  internal const string INVALID_INPUT = "ROXY0108";
  internal const string UNSUPPORTED_PARAMETER = "ROXY0109";
  internal const string STRUCTURAL_CALL = "ROXY0110";
  internal const string LARGE_INPUT = "ROXY0111";
  internal const string REDUNDANT_FILTER = "ROXY0112";
  internal const string INVALID_RESOURCE = "ROXY0113";
  internal const string DUPLICATE_RESOURCE = "ROXY0114";
  internal const string INVALID_COMMANDS = "ROXY0115";
  internal const string INVALID_OPTIONAL = "ROXY0116";
  internal const string INVALID_CHANGE_FILTER = "ROXY0117";
  internal const string SELF_ORDER = "ROXY0118";
  internal const string CONTRADICTORY_ORDER = "ROXY0119";
  internal const string DUPLICATE_ORDER = "ROXY0120";
  internal const string ORDER_WITHOUT_EFFECT = "ROXY0121";

  internal const string PARALLEL_WRITES_RESOURCE = "ROXY0122";

  // ROXY0123 was the rule against recording commands from a parallel system. It was retired when they became
  // able to, and the number stays unused.
  internal const string PARALLEL_SHARES_REFERENCE = "ROXY0124";
  internal const string PARALLEL_WITHOUT_EFFECT = "ROXY0125";
  internal const string CONFLICTING_LOOKUP = "ROXY0126";
  internal const string PARALLEL_WRITES_LOOKUP = "ROXY0127";
  internal const string FILE_LOCAL_ARGUMENT = "ROXY0128";
  internal const string BUFFER_AS_COMPONENT = "ROXY0129";
  internal const string INVALID_MODULE_SHAPE = "ROXY0201";
  internal const string MULTIPLE_MODULES = "ROXY0202";
  internal const string REGISTERS_WITHOUT_MODULE = "ROXY0203";
}

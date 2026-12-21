// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Queries;

internal readonly record struct QueryArchetypeUpdate(QueryPlan Plan, QueryArchetypeBinding Binding);

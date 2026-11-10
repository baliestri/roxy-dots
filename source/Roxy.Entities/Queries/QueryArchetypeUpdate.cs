// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under zlib license.
// See the LICENSE file in the repository root for full license text.

namespace Roxy.Entities.Queries;

internal readonly record struct QueryArchetypeUpdate(QueryPlan Plan, QueryArchetypeBinding Binding);

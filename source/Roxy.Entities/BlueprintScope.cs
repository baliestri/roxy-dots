// Copyright (c) Bruno Sales <me@baliestri.dev>. Licensed under the zlib/libpng License.
// See the LICENSE file in the repository root for full license text.

using Roxy.Entities.Access;
using Roxy.Entities.Storage;

namespace Roxy.Entities;

/// <summary>
///   Entities created together, shown chunk by chunk under the exclusive access that created them. Copies and
///   enumerators share its generational lifetime. The entities stay when it is disposed.
/// </summary>
public readonly ref struct BlueprintScope {
  private readonly World? _owner;
  private readonly CreationTemplate? _template;
  private readonly AccessToken _token;

  internal BlueprintScope(World owner, CreationTemplate template, AccessToken token) {
    _owner = owner;
    _template = template;
    _token = token;
  }

  /// <summary>Enumerates the chunks that hold the new entities, in no specified order.</summary>
  public Enumerator GetEnumerator() {
    var owner = _owner ?? throw new InvalidOperationException("Scope has no owning World.");
    owner.ValidateCreation(_token);
    return new Enumerator(owner, _template!, _token);
  }

  /// <summary>Ends the access. Disposing it again does nothing.</summary>
  public void Dispose()
    => _owner?.Release(_token);

  /// <summary>Enumerates the chunks that hold the new entities.</summary>
  public ref struct Enumerator {
    private readonly World? _owner;
    private readonly CreationTemplate? _template;
    private readonly AccessToken _token;
    private int _index = -1;

    internal Enumerator(World owner, CreationTemplate template, AccessToken token) {
      _owner = owner;
      _template = template;
      _token = token;
    }

    /// <summary>The new rows of the chunk at the current position.</summary>
    public BlueprintChunk Current {
      get
      {
        var rows = Owner.CreatedRows(_token);
        return (uint)_index < (uint)rows.Length
          ? new BlueprintChunk(Owner, _template!, _token, rows[_index])
          : throw new InvalidOperationException("Enumerator is not positioned on a chunk.");
      }
    }

    /// <summary>Advances to the next chunk. Returns false when there is none.</summary>
    public bool MoveNext() {
      var count = Owner.CreatedRows(_token).Length;
      if (_index < count) {
        _index++;
      }

      return _index < count;
    }

    private readonly World Owner => _owner ?? throw new InvalidOperationException("Enumerator has no owning World.");
  }
}

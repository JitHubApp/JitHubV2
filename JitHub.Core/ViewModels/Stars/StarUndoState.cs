using System.Collections.Generic;
using JitHub.Core.Services.Stars;

namespace JitHub.Core.ViewModels.Stars;

public sealed record StarUndoState(StarLibraryItem Item, IReadOnlyList<string> CategoryIds);

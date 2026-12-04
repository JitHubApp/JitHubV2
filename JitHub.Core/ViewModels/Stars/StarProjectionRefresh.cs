using System;

namespace JitHub.Core.ViewModels.Stars;

[Flags]
internal enum StarProjectionRefresh
{
    None = 0,
    SyncStatus = 1,
    Navigation = 2,
    Repositories = 4
}

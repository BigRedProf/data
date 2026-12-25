using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("BigRedProf.Data.Storage.Test")]
[assembly: InternalsVisibleTo("BigRedProf.Data.Storage.ChildProcessFixture")]

// Grants a consumer-side proof (tests/Storage.KeepsakeConsumer.Test, issue #152) the same
// friend access as the in-tree test projects above, but reached only by restoring the local-only
// package script/keepsake-wave1-proof.ps1 packs -- never a ProjectReference. This does not make
// Vault/Chronicle public; it only lets one more specifically-named assembly see `internal`, the
// same mechanism already in place, which still works once that assembly is restored from a
// package instead of built in this solution. See #130 for the still-open IsPackable decision.
[assembly: InternalsVisibleTo("BigRedProf.Data.Storage.KeepsakeConsumer.Test")]

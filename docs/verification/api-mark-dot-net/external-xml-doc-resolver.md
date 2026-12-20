## ExternalXmlDocResolver

### Verification Approach

`ExternalXmlDocResolver` is unit-tested with temporary directories and files
created by each test's arrange step (mirroring `XmlDocReaderTests`'s
temporary-file style). Each test creates a small directory tree simulating a
reference assembly DLL and its XML documentation file (in the conventional
sibling location, or under `ref/`/`lib/` folders to exercise the swap
fallback), calls `TryGetMember`, and deletes the temporary directory in a
`finally` block. No mocking is required; the class has no injectable
dependencies beyond plain file system paths.

### Test Environment

Tests require write access to a temporary directory under
`Path.GetTempPath()`. No external service, network dependency, or fixture
assembly is needed — the "reference assembly DLL" files used in tests are
empty placeholder files, because `ExternalXmlDocResolver` never parses the DLL
itself, only path strings and the sibling/`ref`/`lib`-swapped XML file.

### Acceptance Criteria

- All `ExternalXmlDocResolver` tests pass with zero failures.
- `TryGetMember` resolves a member from the conventional sibling `.xml` file.
- `TryGetMember` returns `null` when no XML documentation file exists anywhere for the configured reference path.
- `TryGetMember` falls back to a `lib/` folder XML doc file when the reference assembly DLL sits under `ref/` with no
  sibling XML doc of its own.
- `TryGetMember` falls back to a `ref/` folder XML doc file when the reference assembly DLL sits under `lib/` with no
  sibling XML doc of its own.
- `TryGetMember` searches all configured reference paths in order, using the second path's documentation when the member
  is absent from the first path's documentation.
- `ExternalXmlDocResolver` parses each reference assembly's XML documentation file at most once and caches the result,
  verified by deleting the file after a successful lookup and confirming a second, different member from the same file
  still resolves.
- `TryGetMember` returns `null` when constructed with an empty reference-path list.
- `TryGetMember` returns `null` (rather than throwing) when a reference assembly's XML documentation file exists but
  contains malformed/corrupt XML.
- A repeated `TryGetMember` miss for the same member ID is served from the negative per-member cache without re-reading
  the underlying XML documentation file from disk.
- The constructor throws `ArgumentNullException` when `referenceAssemblyPaths` is `null`.
- The constructor filters out blank (empty/whitespace-only) reference-path entries rather than normalizing them into a
  bogus current-working-directory search path.
- `TryGetMember(memberId, declaringAssemblyHint)` probes only the hinted reference path's documentation, and no other
  configured path, when the hint matches a configured reference path's simple assembly name and the member is found
  there.
- `TryGetMember(memberId, declaringAssemblyHint)` falls back to the full in-order scan of every configured reference
  path when the hint is absent, does not match any configured path, or the hinted path does not contain the member.
- `TryGetMember(memberId, declaringAssemblyHint, declaringAssemblyPath)` finds a member in the XML documentation
  beside the loaded declaring assembly file when it is not configured, and falls back to the configured paths when
  that file has no documentation.
- `TryGetMember` returns member elements that keep the whitespace between two inline elements.

### Test Scenarios

**TryGetMember resolves a member from the sibling XML file**: Verifies that
when a reference assembly DLL has a conventional sibling `.xml` file
containing the requested member, `TryGetMember` returns that member's
`<member>` element. This scenario is tested by
`ExternalXmlDocResolver_TryGetMember_SiblingXmlPresent_ReturnsMember`.

**TryGetMember returns null when no documentation file exists**: Verifies
that when neither a sibling `.xml` file nor a `ref/`/`lib/`-swapped `.xml`
file exists for the configured reference path, `TryGetMember` returns `null`
rather than throwing. This scenario is tested by
`ExternalXmlDocResolver_TryGetMember_NoDocAnywhere_ReturnsNull`.

**TryGetMember resolves via the ref-to-lib folder swap**: Verifies that when
the reference assembly DLL sits under a `ref/` folder with no sibling XML doc
of its own, but a `lib/` folder (with the `ref` segment swapped to `lib`)
contains the matching `.xml` file, `TryGetMember` finds and returns the
member from that swapped location. This scenario is tested by
`ExternalXmlDocResolver_TryGetMember_RefLibFolderSwap_LibXmlPresentUnderRefDll_ReturnsMember`.

**TryGetMember resolves via the lib-to-ref folder swap**: Verifies the swap
in the other direction — the reference assembly DLL sits under a `lib/`
folder with no sibling XML doc, but the corresponding `ref/` folder contains
the matching `.xml` file. This scenario is tested by
`ExternalXmlDocResolver_TryGetMember_RefLibFolderSwap_RefXmlPresentUnderLibDll_ReturnsMember`.

**TryGetMember searches multiple reference paths in order**: Verifies that
when the first configured reference path's documentation does not contain the
requested member but the second configured path's documentation does,
`TryGetMember` returns the member from the second path — confirming the
"search all configured reference paths" requirement. This scenario is tested
by `ExternalXmlDocResolver_TryGetMember_SecondReferencePathMatches_ReturnsMemberFromSecondPath`.

**ExternalXmlDocResolver caches parsed documentation across calls**: Verifies
the "lazily parse and cache — do not eagerly parse" requirement using a
black-box technique: `TryGetMember` is called once successfully, the
underlying XML file is then deleted from disk, and `TryGetMember` is called
again for a different member defined in the same (now-deleted) file. The
second call still succeeding proves the file was parsed once and its member
index cached, rather than re-read from disk on every call. This scenario is
tested by
`ExternalXmlDocResolver_TryGetMember_CachesParsedDocAcrossCalls_DeletedFileStillResolvesSecondCall`.

**TryGetMember returns null for an empty reference-path list**: Verifies that
constructing `ExternalXmlDocResolver` with an empty list degrades gracefully —
`TryGetMember` returns `null` for any member ID rather than throwing. This
scenario is tested by
`ExternalXmlDocResolver_TryGetMember_EmptyReferencePathList_ReturnsNull`.

**TryGetMember degrades gracefully on a corrupt XML documentation file**: Verifies
that when a reference assembly's sibling `.xml` file exists but contains malformed
XML, `TryGetMember` returns `null` instead of propagating the parse exception,
confirming the narrow `catch` in `LoadMembers` for `System.Xml.XmlException` (along
with `IOException`/`UnauthorizedAccessException`) degrades a single problematic
reference assembly to "no documentation available" without failing the whole
generation run. This scenario is tested by
`ExternalXmlDocResolver_TryGetMember_CorruptXmlDocFile_ReturnsNullWithoutThrowing`.

**Repeated misses are served from the negative cache without re-reading disk**:
Verifies that once `TryGetMember` has returned `null` for a given member ID, a
second call for the same member ID does not re-touch the file system — proven by
rewriting the underlying XML file between the first and second call to add a
matching `<member>` entry for the missed ID, then confirming the second call
still returns `null`. A non-caching implementation would observe the newly
added entry and return non-null, so the second call still returning `null`
proves the negative result came from the cache rather than a fresh disk read.
This scenario is tested by
`ExternalXmlDocResolver_TryGetMember_RepeatedMissForSameMember_DoesNotReReadDiskAfterFirstMiss`.

**Constructor rejects a null reference-path list**: Verifies that constructing
`ExternalXmlDocResolver` with a `null` `referenceAssemblyPaths` argument throws
`ArgumentNullException` immediately rather than deferring the failure to the first
`TryGetMember` call. This scenario is tested by
`ExternalXmlDocResolver_Constructor_NullReferencePaths_ThrowsArgumentNullException`.

**Constructor filters blank reference-path entries**: Verifies that
constructing `ExternalXmlDocResolver` with only empty/whitespace-only entries
does not throw, that `TryGetMember` returns `null` for any member ID, and —
via reflection on the private `_referenceAssemblyPaths` field — that the
resulting effective reference-path set is empty, proving the blank entries
were dropped before normalization rather than resolving to a bogus
current-working-directory search path. This scenario is tested by
`ExternalXmlDocResolver_Constructor_BlankAndWhitespacePaths_IgnoredWithoutThrowing`.

**TryGetMember with a correct hint only probes the hinted path**: Verifies
the performance-motivated fast path used when `DotNetGenerator` supplies a
declaring-assembly hint: with five unrelated configured reference paths (each
defining a colliding member ID with the wrong documentation) plus one hinted
path defining the correct documentation, `TryGetMember(memberId,
declaringAssemblyHint)` returns the hinted path's member and — verified via
reflection on the private `_docsByReferencePath` cache — never parses any of
the unrelated paths. The hinted path is placed last in configuration order so
that an in-order fallback scan would find a wrong match first, distinguishing
the fast path from a full scan. This scenario is tested by
`ExternalXmlDocResolver_TryGetMemberWithHint_CorrectHint_OnlyProbesHintedPathNotOthers`.

**TryGetMember falls back to a full scan when the hint does not match**:
Verifies that a hint naming an assembly not among the configured reference
paths (e.g. stale or incorrect) does not prevent a real, resolvable member
from being found — `TryGetMember` still returns the correct member by
falling back to the full in-order scan across every configured reference
path. This scenario is tested by
`ExternalXmlDocResolver_TryGetMemberWithHint_HintMatchesNoConfiguredPath_FallsBackToFullScan`.

**TryGetMember falls back to a full scan when the hinted path lacks the member**:
Verifies the distinct case where a hint correctly matches a configured
reference path's assembly name, but that path's XML documentation does not
contain the requested member (e.g. it only declares an unrelated member) —
`TryGetMember` does not stop after the hinted-path miss, but falls back to
the full in-order scan and finds the member in a different configured
reference path. Without this fallback, the fast path could make a valid
member in another configured reference path permanently unreachable. This
scenario is tested by
`ExternalXmlDocResolver_TryGetMemberWithHint_HintMatchesConfiguredPathButMemberMissing_FallsBackToFullScan`.

**Documentation beside the loaded declaring assembly**: Arrange a configured `Configured.dll` without XML and a
`Loaded.dll` with `Loaded.xml` beside it that is not configured. Expected: the two-argument lookup with the hint
`Loaded` finds nothing, and the three-argument lookup with the path of `Loaded.dll` returns the member. Tested by
`ExternalXmlDocResolver_TryGetMember_DeclaringAssemblyPathNotConfigured_ReadsSiblingXml`.

**Loaded assembly without documentation falls back**: Arrange a configured `Configured.dll` with XML and a loaded
`Loaded.dll` without. Expected: the three-argument lookup returns the member from the configured path. Tested by
`ExternalXmlDocResolver_TryGetMember_DeclaringAssemblyPathWithoutXml_FallsBackToConfiguredPaths`.

**Whitespace between inline elements is kept**: Arrange a sibling XML file whose summary is `<c>a</c> <c>b</c>`.
Expected: the returned summary element's value is `a b`, not `ab`. Tested by
`ExternalXmlDocResolver_TryGetMember_SpaceBetweenInlineElements_KeepsWhitespace`.

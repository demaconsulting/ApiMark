## SharpFuzz

### Verification Approach

SharpFuzz has no self-validation, and the instrumentation and the fuzzing run only in the scheduled fuzz campaign,
which is not part of the build and has no pass or fail result that a requirement can name. The evidence that the build
records is therefore indirect but complete in what it can claim: the fuzz targets are the code that SharpFuzz
instruments and drives, and the corpus replay tests of `test/ApiMark.Fuzz.Tests` compile the same target source files
into the test project and run every committed seed through its target, on every build and on every supported platform
and runtime. A seed that exposes a defect, a target that was renamed or removed, a corpus folder that no target reads,
or a target without a seed fails the build. The tests of each target show that it accepts the documented errors of the
code it drives and nothing else, and that its oracle reports a result that breaks a promise of that code, so a target
that could never fail is not mistaken for evidence: the clang JSON target (pruning, whose fixed layout makes the
selected header owned on every operating system), the clang AST target (the conversion into the C++ model, with the
header bytes from the input), and the VHDL target (the lexer, the body skipper, and the declaration parser).

Each seed runs on a background task with a deadline of 30 seconds, through the same `SeedReplay` mechanism that the
`replay` command of the harness uses, so a target that hangs fails the test and names the seed instead of hanging the
run. The first hang ends a replay (the stuck work cannot be cancelled in the process). Memory exhaustion is not
isolated in the normal test run: the scheduled libFuzzer runs catch it through the .NET heap limit that `run-fuzz.ps1`
sets for the target process (`DOTNET_GCHeapHardLimit`, 4 GiB).

The scheduled campaign adds supplementary evidence that is not part of the trace matrix: the workflow instruments the
assemblies with the pinned `sharpfuzz` tool, runs each target with LibFuzzer, and records the log (executions per
second, the coverage features that grew) and any crash artifacts. A campaign in which the coverage features (`ft:`) of a
target do not grow shows that the instrumentation is not effective, which is investigated before the campaign result is
accepted.

**Limitation**: the scheduled workflow does not run in a pull request and is not linked to a requirement. If it were
disabled, the build would still replay the corpora and pass; a reviewer must therefore check that the workflow has run
recently when this item is reviewed.

### Test Environment

The CI build job on Windows, Ubuntu, and macOS, which runs `test/ApiMark.Fuzz.Tests` with the other test projects. The
tests need no clang, no network, and no SharpFuzz or libFuzzer binary: the seeds are copied next to the test assembly.

### Acceptance Criteria

- Every test linked to `ApiMark-OTS-SharpFuzz-Instrumentation` passes on every build platform and runtime.
- `pwsh ./fuzz/run-fuzz.ps1 -Mode Build` publishes and instruments the harness without error, and a campaign run of
  every target shows coverage features that grow (the supplementary evidence above).

### Test Scenarios

**Corpus replay**: for every registered target (one test case each), every seed of `fuzz/corpus/{target}`, including
the regression seeds of earlier findings, is run through the target and handled, and a target whose corpus folder is
missing or empty fails. Tested by `FuzzCorpus_Replay_EveryTarget_EveryInputIsHandled`.

**Every target has seeds**: no registered target has an empty corpus. Tested by
`FuzzCorpus_Seeds_EveryTarget_HasAtLeastOneSeed`.

**Registry and corpus folders agree**: the corpus folders next to the tests and the registered target names are equal
and not empty. Tested by `FuzzCorpus_Registry_EveryTarget_IsRegistered`.

**Hang deadline**: a target that never returns is reported, with a 200 ms deadline, as a hang that names the input,
while a quick target is a success and a throwing target is reported with its exception. Tested by
`FuzzCorpus_SeedReplay_HangingTarget_ReportsFailureNamingSeed`.

**First hang ends the replay**: of three inputs, the throw of the first and the hang of the second are reported and the
third is never started. Tested by `FuzzCorpus_SeedReplay_RunAll_HangEndsReplay`.

**Every input replayed without a hang**: three throwing inputs are all replayed and reported. Tested by
`FuzzCorpus_SeedReplay_RunAll_NoHang_ReplaysEveryInput`.

**Stack trace on the command line**: the description of an exception holds the input name, the type, the message, and
a stack frame. Tested by `FuzzCorpus_SeedReplay_IncludeStackTrace_DescribesExceptionWithStack`.

**Resource exhaustion is not one failure**: an `OutOfMemoryException` reaches the caller. Tested by
`FuzzCorpus_SeedReplay_ResourceFatalException_IsRethrown`.

**Documented errors are handled**: input that is not valid JSON and a property name that holds an escaped lone
surrogate return normally. Tested by `ClangJsonTarget_Run_InvalidJson_ReturnsNormally` and
`ClangJsonTarget_Run_PropertyNameWithLoneSurrogate_ReturnsNormally`.

**Unexpected JSON types are tolerated**: a location file that is a number is ignored, pruning succeeds, and the target
accepts the pruned document. Tested by `ClangJsonTarget_Prune_LocationFileOfUnexpectedJsonType_IsIgnored`.

**Only documented exceptions are accepted**: an `InvalidOperationException` is accepted only when it is a decode failure
of System.Text.Json (thrown by that assembly, without an inner exception) whose message the validity check got from the
same reader for a string of the input (also in an input it then rejects), through both `GetString` and
`ValueTextEquals`, or when it wraps the `IOException` or `UnauthorizedAccessException` of the scratch folder or
temporary file; any other one is a defect, also for an input that holds a string that cannot be decoded
(System.Text.Json reading a number as a string, the decode message thrown by other code or wrapped with another cause, a
decode failure of a string the input does not hold), and so is any subtype. Tested by
`ClangJsonTarget_IsDocumentedFailure_UndocumentedInvalidOperation_IsDefect`,
`ClangJsonTarget_IsDocumentedFailure_InvalidOperationOutsideDecodePath_IsDefect`,
`ClangJsonTarget_IsDocumentedFailure_DocumentedInvalidOperation_IsAccepted`, and
`ClangJsonTarget_TryReadFirstValue_UndecodableString_IsRecorded`.

**Ownership on every operating system**: with the fixed layout, a record of the selected header keeps its field and a
record of another header loses it. Tested by `ClangJsonTarget_Run_SelectedHeaderDeclaration_KeepsInner`.

**The oracle accepts real output and reports violations**: the real pruned document passes, while a pruned document
that lost a root property, lost a top-level node, grew larger than its input, or changed a property of a top-level node
other than `inner` is reported as a `FuzzCrashException`; the validity check reads only the first JSON value. Tested by
`ClangJsonTarget_CheckPruned_RealPruneOutput_DoesNotThrow`,
`ClangJsonTarget_CheckPruned_RootPropertyDropped_ThrowsFuzzCrashException`,
`ClangJsonTarget_CheckPruned_TopLevelNodeDropped_ThrowsFuzzCrashException`,
`ClangJsonTarget_CheckPruned_OutputLargerThanInput_ThrowsFuzzCrashException`,
`ClangJsonTarget_CheckPruned_TopLevelPropertyChanged_ThrowsFuzzCrashException`, and
`ClangJsonTarget_TryReadFirstValue_TrailingContentAndInvalidJson_ReadsFirstValueOnly`.

**The oracle compares kept nodes at every depth**: the real pruned document of nested namespaces, in which pruning
reduces one namespace's children and leaves out those of a namespace with a reserved name, passes; a pruned document in
which a kept child of a namespace was replaced by an empty object, changed its `name` or its `kind`, or changed places
with its sibling, in which a node inside a kept record changed its `kind`, or which left out the children of a namespace
whose name is not reserved, is reported as a `FuzzCrashException` that names the place; of repeated `inner` properties
that pruning can leave out, only keeping the last one is accepted; and a node that moved an `inner` that pruning can
leave out to after a later property, or gained a trailing property, is reported. Tested by
`ClangJsonTarget_CheckPruned_RealPruneOutputWithNamespaces_DoesNotThrow`,
`ClangJsonTarget_CheckPruned_RetainedChildReplacedByEmptyObject_ThrowsFuzzCrashException`,
`ClangJsonTarget_CheckPruned_RetainedChildNameChanged_ThrowsFuzzCrashException`,
`ClangJsonTarget_CheckPruned_RetainedChildKindChanged_ThrowsFuzzCrashException`,
`ClangJsonTarget_CheckPruned_RetainedChildrenReordered_ThrowsFuzzCrashException`,
`ClangJsonTarget_CheckPruned_NamespaceInnerDropped_ThrowsFuzzCrashException`,
`ClangJsonTarget_CheckPruned_RepeatedInnerPartlyDropped_AcceptsOnlyLastKept`, and
`ClangJsonTarget_CheckPruned_TrailingPropertyMovedOrAdded_ThrowsFuzzCrashException`.

**VHDL: documented errors and nesting limits are handled**: a valid source with an entity, its generics and ports, an
architecture, and a generic package is parsed and passes the oracles; a syntax error, parentheses one level deeper than
the limit of the body skipper (while parentheses at the limit are parsed), package declarations nested beyond the
rule-depth limit of the parser (a documented error, not a stack overflow), and bytes that are not valid UTF-8 return
normally. Tested by `VhdlTarget_Run_FixtureEntity_ReturnsNormally`, `VhdlTarget_Run_SyntaxError_ReturnsNormally`,
`VhdlTarget_Run_ParenthesesDeeperThanLimit_ReturnsNormally`,
`VhdlTarget_Run_PackagesNestedBeyondParserLimit_ReturnsNormally`, and `VhdlTarget_Run_InvalidUtf8_ReturnsNormally`.

**VHDL: only the parser's syntax error is accepted**: an `InvalidOperationException` is accepted only when it is of
exactly that type, thrown by the VHDL library, without an inner exception, and with the message prefix of the syntax
error for the target's display name; the same message thrown by other code, a real syntax error for another file name,
an exception with an inner exception, and a subtype are defects. Tested by
`VhdlTarget_IsDocumentedFailure_ParserSyntaxError_IsAccepted` and
`VhdlTarget_IsDocumentedFailure_UndocumentedInvalidOperation_IsDefect`.

**VHDL: the oracle reports violations**: a model whose last port of the last entity has a name that is not in the
source, whose last package generic has an empty name, or that names another file is reported as a `FuzzCrashException`
that names the item. Tested by `VhdlTarget_CheckModel_NameNotInSource_ThrowsFuzzCrashException` and
`VhdlTarget_CheckModel_OtherFilePath_ThrowsFuzzCrashException`.

**Clang AST: input format**: an input without a NUL byte is all JSON and its header has no source; an input is split at
its first NUL byte, and the header keeps every byte after it, later NUL bytes included. Tested by
`ClangAstTarget_Split_InputWithoutSeparator_HasNoHeaderSource` and
`ClangAstTarget_Split_SeveralSeparators_SplitsAtFirstNul`.

**Clang AST: documented errors and offsets are handled**: JSON cut short, a property name that holds an escaped lone
surrogate, a string that only the walk decodes and that holds one (its exception is correlated with the validity check
by its message and its thrower), and offsets past the end of the header bytes return normally; the header bytes of the
input reach the conversion, which shows a default argument as written in them. Tested by
`ClangAstTarget_Run_InvalidJson_ReturnsNormally`, `ClangAstTarget_Run_PropertyNameWithLoneSurrogate_ReturnsNormally`,
`ClangAstTarget_Run_StringWithLoneSurrogateReadByWalk_ReturnsNormally`,
`ClangAstTarget_Run_OffsetsPastEndOfHeader_ReturnsNormally`, and
`ClangAstTarget_Parse_HeaderFromInput_RecoversDefaultArgumentAsWritten`.

**Clang AST: only documented exceptions are accepted**: the wrapped JSON error of the conversion is accepted for an
input that the validity check rejects and is a defect for one that it accepts; the exception that System.Text.Json
throws for a value of an unexpected JSON type, a subtype, a wrapped JSON error thrown by another assembly, and an
exception without the message prefix or without the inner JSON exception are defects. Tested by
`ClangAstTarget_IsDocumentedFailure_WrappedJsonExceptionOnInvalidInput_IsAccepted`,
`ClangAstTarget_IsDocumentedFailure_WrappedJsonExceptionOnValidInput_IsDefect`, and
`ClangAstTarget_IsDocumentedFailure_UndocumentedInvalidOperation_IsDefect`.

**Clang AST: the oracle accepts real output and reports violations**: the real result of a class with a nested class and
a member passes; the same result with the location of the last member of the last nested class moved to another header,
or with an error line, is reported as a `FuzzCrashException` that names the member. Tested by
`ClangAstTarget_CheckResult_RealParseOutput_DoesNotThrow` and
`ClangAstTarget_CheckResult_DeclarationOfOtherFile_ThrowsFuzzCrashException`.

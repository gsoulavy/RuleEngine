# GSoulavy.RuleEngine 4.0

[![.NET](https://github.com/gsoulavy/RuleEngine/actions/workflows/ci.yml/badge.svg)](https://github.com/gsoulavy/RuleEngine/actions/workflows/ci.yml)
[![Release to NuGet](https://github.com/gsoulavy/RuleEngine/actions/workflows/release.yml/badge.svg)](https://github.com/gsoulavy/RuleEngine/actions/workflows/release.yml)
[![NuGet](https://img.shields.io/nuget/v/GSoulavy.RuleEngine)](https://www.nuget.org/packages/GSoulavy.RuleEngine/)

RuleEngine evaluates expressions against .NET objects and collections. You can ask for a Boolean decision, get a report explaining each rule's outcome, or compile a typed expression for repeated use. The library targets **.NET Standard 2.0** and uses `System.Linq.Dynamic.Core`.

### What's new

- **4.0** · [Decision tables](#decision-tables) select typed outcomes from rows. [JSON decision tables](#json-decision-tables) add serialization and checked reloading.
- **3.5** · [Simulation and version history](#simulation-and-version-history) compare decisions before activation and support rollback.
- **3.4** · [Dependency injection and ASP.NET Core](#dependency-injection-and-aspnet-core) provide shared services and Minimal API validation.
- **3.3** · [Fluent definitions](#fluent-definitions) combine typed predicates and expressions.
- **3.2** · [Nested groups](#nested-groups) combine conditions with `All`, `Any`, `Not` and `AtLeast`.
- **3.1** · [GSoulavy.RuleEngine.Json](#json-rule-configuration) adds versioned JSON documents, snapshot export and checked reloading.

[Quick start](#quick-start) · [Decision tables](#decision-tables) · [Choosing a method](#choosing-a-method) · [Rule selection](#rule-selection) · [Rule metadata and severity](#rule-metadata-and-severity) · [Named parameters](#named-parameters) · [Reports and diagnostics](#reports-and-diagnostics) · [Managing rules](#managing-rules) · [JSON configuration](#json-rule-configuration) · [Caching](#caching) · [Upgrading](#upgrading) · [Development](#development)

## Quick start

Choose one package. For rules defined in code, use the core package or reference `GSoulavy.RuleEngine/GSoulavy.RuleEngine.csproj` from a local checkout.

```sh
dotnet add package GSoulavy.RuleEngine --version 4.0.0
```

For JSON configuration, use the following package or reference `GSoulavy.RuleEngine.Json/GSoulavy.RuleEngine.Json.csproj`. NuGet brings in both the core and `System.Text.Json`.

```sh
dotnet add package GSoulavy.RuleEngine.Json --version 4.0.0
```

A **fact** is the input to a rule. Refer to its properties directly, as in `income >= 30000`. Property names ignore case and the `f.` prefix is optional. A **key** groups rules that should run together. A **registration ID** identifies one rule within a kernel, even when multiple rules have the same key.

Paste this example into `Program.cs` in a modern C# console application. The applicant meets the income requirement but fails the age check.

```cs
using System;
using System.Collections.Generic;
using GSoulavy.RuleEngine;

IParameterizedRuleEngine engine = new Kernel();
var applicant = new Applicant("Sam", 17, 42000);

var ageId = engine.RegisterRule(new Rule
{
    Key = "Eligibility",
    Expression = "age >= 18"
});
engine.AddRule(new Rule
{
    Key = "Eligibility",
    Expression = "income >= 30000"
});

var report = engine.ValidateAllDetailed(applicant, "eligibility");
Console.WriteLine($"{report.Status} ({report.PassedCount}/{report.MatchedCount} passed)");
foreach (var item in report.Results)
    Console.WriteLine($"{item.Status}  {item.Expression}");

public sealed record Applicant(string? Name, int Age, int Income);
```

Expected output

```text
Failed (1/2 passed)
Failed  age >= 18
Passed  income >= 30000
```

Except for the standalone web app, try each C# example independently by inserting it **before the `Applicant` declaration** in this program. Start with the original two rules each time.

## Choosing a method

| What you need | Method | Return value |
| --- | --- | --- |
| Test one expression without registering it | `Validate(fact, expression)` | `bool` |
| Require every matching rule to pass | `ValidateAll(fact, key)` | `bool` |
| Require at least one matching rule to pass | `ValidateAny(fact, key)` | `bool` |
| Explain one expression | `ValidateDetailed(fact, expression)` | `ValidationResult` |
| Inspect all outcomes for an all-or-any decision | `ValidateAllDetailed(fact, key)` or `ValidateAnyDetailed(fact, key)` | `ValidationResult` |
| Check registered expressions without a fact | `CheckRules<T>(key)` | `ValidationResult` |
| Check a proposed set without changing the active rules | `CheckProposedRules<T>(rules, parameters)` | `ValidationResult` |
| Check and activate a complete set in one operation | `TryReplaceRules<T>(rules, out report, parameters)` | `bool` |
| Load and activate JSON with the optional package | `ReloadJson<T>(json, parameters)` or `ReloadJsonFile<T>(path, parameters)` | `JsonReloadResult` |
| Follow changes to a JSON file | `WatchJsonFileAsync<T>(path, interval, onReload, cancellationToken, parameters)` | `Task` |
| Calculate a value of a chosen type | `Evaluate<T, TR>(fact, expression)` | `TR` |
| Obtain a reusable function | `Compile<T, TR>(expression)` | `Func<T, TR>` |
| Select typed outcomes using a [decision table](#decision-tables) | `table.Evaluate(input, parameters)` | `DecisionResult<TOutput>` |
| Check table conditions and coverage | `table.Analyze(parameters)` | `DecisionAnalysis` |

Use `IKernel` for the original Boolean and registration methods. `IRuleEngine` extends it with typed evaluation, reports and rule management. `IParameterizedRuleEngine` adds the 3.0 parameter overloads and checked replacement methods. `IRuleGroupEngine` adds group validation and diagnostics. `Kernel` implements all four. Share the same kernel instance when callers need the same registrations and cache.

## Rule selection

- **Rule keys ignore case by default.** `Eligibility` and `eligibility` select the same group. Matching uses `StringComparer.OrdinalIgnoreCase`. Keys are never trimmed, so empty and whitespace keys are literal strings.
- Omit the key or pass `null` to select all enabled rules, including those with no key.
- Multiple registrations with the same key or expression are separate rules. The engine evaluates matches in registration order.
- Disabled rules do not participate in decisions. You can still list, inspect, check and remove them.
- **Both Boolean methods return `false` if nothing matches.** This includes an empty kernel, an unknown key and a group whose rules are all disabled.
- Direct expressions passed to `Validate`, `ValidateDetailed`, `Evaluate` and `Compile` do not consult or change the registrations.

```cs
Console.WriteLine(engine.Validate(applicant, "age >= 16"));      // True
Console.WriteLine(engine.ValidateAll(applicant, "eligibility")); // False
Console.WriteLine(engine.ValidateAny(applicant, "eligibility")); // True
Console.WriteLine(engine.ValidateAny(applicant, "ELIGIBILITY")); // True
Console.WriteLine(engine.ValidateAny(applicant));                // True
```

### Case sensitivity

| What is compared | Default behavior |
| --- | --- |
| Property names | `income`, `Income` and `f.INCOME` all refer to `Applicant.Income`. |
| Parameter names | `@Min` and `@min` refer to the same parameter, even with strict rule keys. |
| Rule keys | Case-insensitive for validation, checks, listing and removal. You can opt into case-sensitive keys per kernel. |
| String values | `name == "Sam"` and `name == "sam"` give different results for the sample applicant. |
| Expression text | Exact text identifies cache entries and is used when removing a rule by value. |

To keep version 1 key matching, select `StringComparer.Ordinal` behavior when creating the kernel. The setting is fixed for the lifetime of the kernel and affects only keys.

```cs
var strict = new Kernel(caseSensitiveRuleKeys: true, expressionCacheCapacity: 512);
strict.AddRule(new Rule {Key = "Eligibility", Expression = "INCOME >= 30000"});

Console.WriteLine(strict.ValidateAny(applicant, "Eligibility")); // True
Console.WriteLine(strict.ValidateAny(applicant, "eligibility")); // False
Console.WriteLine(strict.Validate(applicant, "name == \"Sam\"")); // True
Console.WriteLine(strict.Validate(applicant, "name == \"sam\"")); // False
```

Registrations retain their original spelling. In the quick start, `report.Key` is the requested `"eligibility"` and both entries in `report.Results` have `Key` equal to `"Eligibility"`.

### Short-circuiting and errors

`ValidateAll` stops at the first failed required rule. `ValidateAny` stops at the first successful required rule. Both evaluate advisories they reach in registration order. If a rule they reach throws, the exception propagates. A skipped rule is never compiled or executed by that call.

Detailed methods evaluate **every** selected rule. A compilation or evaluation error takes precedence over an ordinary pass or failure, including in `ValidateAnyDetailed`. The table assumes the default severity for all rules.

| Outcomes in registration order | `ValidateAll` | `ValidateAny` | `ValidateAllDetailed` status | `ValidateAnyDetailed` status |
| --- | --- | --- | --- | --- |
| No matches | `false` | `false` | `NoMatchingRules` | `NoMatchingRules` |
| Pass, pass | `true` | `true` | `Passed` | `Passed` |
| Pass, fail | `false` | `true` | `Failed` | `Passed` |
| Fail, fail | `false` | `false` | `Failed` | `Failed` |
| Pass, error | Throws | `true` | `Error` | `Error` |
| Fail, error | `false` | Throws | `Error` | `Error` |
| Error, pass | Throws | Throws | `Error` | `Error` |

## Rule metadata and severity

Use a key to select a group, a code to identify a business condition across deployments, and the registration ID to edit a particular entry. Codes are optional, caller-assigned strings. The engine preserves spelling and allows duplicates. Supply the same code on updates and reloads to keep it stable. Names and failure messages are optional display text.

```cs
engine.AddRule(new Rule
{
    Key = "Review",
    Code = "MINIMUM_INCOME",
    Name = "Income review",
    Expression = "Income >= 50000",
    FailureMessage = "Request a second income check.",
    Severity = RuleSeverity.Warning
});

var review = engine.ValidateAllDetailed(applicant, "Review");
Console.WriteLine(review.IsValid); // True
foreach (var failure in review.Failures)
    Console.WriteLine($"{failure.Severity} {failure.Code} — {failure.FailureMessage}");
// Warning MINIMUM_INCOME — Request a second income check.
```

| Severity | When the predicate returns false |
| --- | --- |
| `Error` (default) | A required rule failed. `All` fails. `Any` needs another required rule to pass. |
| `Warning` | Record a warning without blocking the decision. |
| `Information` | Record an informational outcome without blocking the decision. |

Only required rules count toward `All` and `Any`. A passing advisory cannot rescue a failed required rule. A group with only advisories passes both modes if evaluation completes without errors. An empty or fully disabled group still fails. A technical error at **any** severity makes a detailed report unsuccessful.

Each false predicate has status `Failed` and appears in `Failures`, even if the overall decision passes. Its `FailureMessage` is copied verbatim. Successful predicates, checks and technical errors have no failure message. Applications can use `Code` to look up localized messages. Treat `Error.Message` as a diagnostic.

## Named parameters

Use `@Name` to vary a threshold or comparison value without changing the expression text. Supply the values on each call. The engine binds them as typed expression operands and never inserts their text into the rule.

```cs
engine.AddRule(new Rule
{
    Key = "Pricing",
    Expression = "Income >= @MinimumIncome && Name == @ExpectedName"
});
var limits = new { MinimumIncome = 30000, ExpectedName = "Sam" };
Console.WriteLine(engine.ValidateAll(applicant, "pricing", limits)); // True
Console.WriteLine(engine.ValidateAny(applicant, "pricing",
    new { MinimumIncome = 45000, ExpectedName = "Sam" })); // False

var values = new Dictionary<string, object?> { ["Bonus"] = 500 };
var adjusted = engine.Compile<Applicant, int>("Income + @Bonus", values);
Console.WriteLine(adjusted(applicant)); // 42500
Console.WriteLine(engine.Validate("@Bonus", "f == \"@Bonus\"")); // True
```

- Pass an anonymous object or an object with public, readable instance properties. The property type determines the parameter type. Indexers and fields are ignored. Checks compile the property access without reading the getter. A bound delegate keeps the supplied object and reads its properties at invocation.
- You can also supply `IDictionary<string, object?>` or `IReadOnlyDictionary<string, object?>`. The engine takes a shallow snapshot per call. Dictionary values use their runtime types. A null value has type `object`, so prefer a typed property for nullable arithmetic.
- Supply names without the `@` prefix. Use identifier names that are unique ignoring case. Missing names cause a compilation error, even if the fact has a matching property. Quoted text such as `"@Bonus"` stays literal. `f.@Name` explicitly accesses an escaped fact member.
- `Validate`, `ValidateDetailed`, `Evaluate` and `Compile` accept parameters after the expression. For `ValidateAll`, `ValidateAny`, their detailed variants and `CheckRules<T>`, supply the key before the parameters. Pass a null key for all groups.
- `CheckRules<T>`, `CheckProposedRules<T>` and `TryReplaceRules<T>` check the supplied parameter types. They never save default values for future calls. Use the same parameter shape when evaluating.

## Expressions and result types

Write expressions in Dynamic LINQ syntax. Prefer direct property access for ordinary rules. Existing expressions such as `f.Income >= 30000` still work, and you can mix both forms. Use `f` for the fact itself, such as a number, a nullable input or a collection. Inside a nested predicate, use the lambda parameter to make the current element explicit.

The engine binds the fact to the declared generic type `T`. If a variable is typed as `object` or an interface, members found only on the concrete type may be unavailable. Supply the intended type when necessary.

```cs
bool eligible = engine.Validate(applicant,
    "age >= 18 && (income >= 30000 || name == \"Sam\")"); // false
long age = engine.Evaluate<Applicant, long>(applicant, "Age"); // 17
string? name = engine.Evaluate<Applicant, string?>(applicant, "Name"); // "Sam"

IEnumerable<Applicant> group = new[] {applicant, applicant with {Age = 21}};
bool hasAdult = engine.Validate(group, "f.Any(p => p.Age >= 18)"); // true
```

`Validate` requires a Boolean result. `Evaluate<T, TR>` and `Compile<T, TR>` ask the parser for the requested result type and support compatible conversions, such as `int` to `long`. A collection expression can enumerate its input. Consider materializing a sequence that multiple rules will read.

### Nulls and missing data

Use nullable type arguments for nullable facts or results. Rules control how missing values are handled. Guard nullable members before dereferencing them.

```cs
var unnamed = applicant with {Name = null};
bool hasName = engine.Validate(unnamed, "name != null && name.Length > 0"); // false
bool absent = engine.Validate<Applicant?>(null, "f == null");               // true
string? missingName = engine.Evaluate<Applicant, string?>(unnamed, "name"); // null
```

### Trust and expression restrictions

**Only execute rules from trusted authors.** Expressions run inside your process and can access the data and property getters exposed by facts and parameters. Pass user input as data through fact properties or named parameters. Avoid interpolating it into expression strings.

The kernel disables the `new` keyword, casts using quoted type names, and calls to `Equals` and `ToString` on `System.Object`. Type-specific methods such as `string.Equals` remain available. These restrictions do not provide a sandbox. Prefer side-effect-free properties and expressions, especially when using detailed validation.

## Reports and diagnostics

`ValidationResult` is a read-only report. `IsValid` is true only for `Passed`. `Failed` means a condition was false, `Error` means a rule could not be checked or run, and `NoMatchingRules` means the selection was empty.

| Report member | Meaning |
| --- | --- |
| `Mode` | `Single`, `All`, `Any` or `Check` |
| `Key` | The requested key, or `null` for an unfiltered or direct call |
| `Status`, `IsValid`, `HasErrors` | Overall outcome, success flag and presence of rule errors |
| `MatchedCount` | Number of entries in `Results` |
| `PassedCount`, `FailedCount`, `ErrorCount` | Separate counts that add up to `MatchedCount` |
| `Elapsed` | Elapsed time as a `TimeSpan`, including cache lookups and any compilation |
| `Results` | Ordered, read-only list of `RuleResult` entries |
| `Failures` | Read-only subset of `Results` whose predicates returned false, in registration order |

Each `RuleResult` has `RuleId`, `Key`, `Expression`, `Code`, `Name`, `Severity`, `FailureMessage`, `Status`, `IsValid`, `Elapsed`, `CacheHit` and an optional `Error`. Direct expressions use the default severity and have no registration ID, key or business metadata. You can use a registered result's ID to locate the rule that failed, even if several rules share a key.

The counts include all severities. A false predicate increments `FailedCount`. A compilation or evaluation exception increments `ErrorCount`. An ordinary failed rule with `Severity = RuleSeverity.Error` has no exception and leaves `HasErrors` false.

### Diagnosing a rule

```cs
var syntax = engine.ValidateDetailed(applicant, "age >");
var runtime = engine.ValidateDetailed(0, "10 / f > 1");

foreach (var outcome in new[] {syntax, runtime})
{
    var result = outcome.Results[0];
    if (result.Error is { } error)
    {
        Console.WriteLine($"{error.Stage}  {error.ExceptionType}");
        Console.WriteLine(error.Message);
        if (error.Position is int position)
            Console.WriteLine($"Parser position {position}");
    }
}
```

The first expression produces a `Compilation` error. The second compiles successfully and produces an `Evaluation` error when the divisor is zero. `RuleError.Position` is the parser's character position when available. A false predicate has no `RuleError`.

Reports do not retain the fact or exception object. Expression text and exception messages can still contain sensitive information. Review these fields before sending a report to logs or clients.

### Checking rules before running them

`CheckRules<T>(key)` compiles each matching registration as a Boolean predicate, **including disabled rules**, without invoking the predicate. A `Passed` check means the rule compiled. Even the expression `false` passes this check. Runtime problems such as division by zero require a fact to detect.

```cs
var check = engine.CheckRules<Applicant>("eligibility");
Console.WriteLine(check.Mode);        // Check
Console.WriteLine(check.PassedCount); // 2
Console.WriteLine(check.IsValid);     // True
```

Successful checks populate the same cache used for validation. Specify the same fact type you plan to evaluate. Checking an empty selection returns `NoMatchingRules`.

### Exceptions and argument validation

| Situation | Behavior |
| --- | --- |
| Null rule object, collection, replacement or direct expression | `ArgumentNullException` |
| Null element in a rule batch, missing registration expression, or empty or whitespace-only expression | `ArgumentException` |
| Undefined severity, blank dictionary key or duplicate dictionary names ignoring case | `ArgumentException` |
| Non-positive cache capacity | `ArgumentOutOfRangeException` |
| Malformed expression, missing member, restricted syntax or incompatible result | The parser usually throws `ParseException`. Detailed methods record a compilation error. |
| Exception while evaluating a fact | Boolean and typed methods propagate it directly. Detailed methods record an evaluation error. |
| Cancellation | `OperationCanceledException` propagates, including from detailed calls. |

Argument checks run before reporting. Detailed methods also let critical failures such as `OutOfMemoryException` propagate. Registration checks the rule's shape. It cannot check member names or result types until a fact type is known.

## Managing rules

You can use `Rule` or an existing model that implements `IRule`. The interface requires a read/write `string? Key` and a read/write `string Expression`. Custom models can also implement `IRuleMetadata` to expose `Code`, `Name`, `FailureMessage` and `Severity`. Plain `IRule` models remain required rules.

The kernel copies the key, expression, metadata and initial enabled state when a rule is registered. Rules start enabled by default. A model can implement `IRuleState` to supply its initial `bool IsEnabled` value. Editing the source object later leaves the registered values unchanged. Registrations and their IDs live in memory for that kernel.

| Operation | Behavior |
| --- | --- |
| `AddRule(rule)`, `AddRules(rules)` | Append registrations, preserving initial state, duplicates and input order. |
| `RegisterRule(rule)` | Add one rule and return its new `Guid`. |
| `RuleCount` | Count all registrations, including disabled ones. |
| `GetRules(key)` | Return a read-only snapshot of matching `RuleInfo` objects. Omit the key to list all rules, including disabled ones. |
| `UpdateRule(id, replacement)` | Copy a new key, expression and metadata while retaining the ID, position and enabled state. |
| `SetRuleEnabled(id, enabled)` | Include or exclude one registration from validation without deleting it. |
| `RemoveRule(id)` | Remove exactly the identified registration. |
| `RemoveRule(rule)`, `RemoveRules(rules)` | Remove one registration per supplied rule. Prefer the original instance, then compare keys using the kernel's setting and expressions using exact text. A null source key only matches an unkeyed rule in this fallback. |
| `RemoveRulesByKey(key)` | Remove every matching registration, including disabled ones, and return the number removed. By default this includes all case variants. A null key throws `ArgumentNullException`. |
| `ReplaceRules(rules)` | Replace the entire set in one operation. All replacements receive fresh IDs and their supplied initial state. An empty batch clears the set. |
| `CheckProposedRules<T>(rules, parameters)` | Check a separate set without activating it. Parameters are optional. |
| `TryReplaceRules<T>(rules, out report, parameters)` | Activate the exact checked set only if nonempty and free of compilation errors. Parameters are optional. |
| `ClearRules()` | Remove all registrations and return the number removed. |

Each `RuleInfo` exposes `Id`, `Key`, `Expression`, `IsEnabled` and the four metadata properties. Old snapshots and completed reports keep their original values. Removal by value ignores metadata, so use the ID to distinguish otherwise identical registrations. The three ID-based changes return `true` when the ID exists and `false` when it is unknown or has already been removed.

### Edit one registration

```cs
var before = engine.GetRules("eligibility");
engine.UpdateRule(ageId, new Rule {Key = "Eligibility", Expression = "age >= 16"});
Console.WriteLine(before[0].Expression);                         // age >= 18
Console.WriteLine(engine.ValidateAll(applicant, "eligibility")); // True

engine.SetRuleEnabled(ageId, false);
Console.WriteLine(engine.RuleCount);                             // 2
Console.WriteLine(engine.ValidateAllDetailed(applicant).MatchedCount); // 1
engine.SetRuleEnabled(ageId, true);

Console.WriteLine(engine.RemoveRule(ageId));               // True
Console.WriteLine(engine.RemoveRule(ageId));               // False
Console.WriteLine(engine.RemoveRulesByKey("eligibility")); // 1
```

Disabling a rule removes it from the decision. This can change the answer for both `All` and `Any`. Use `UpdateRule` for an in-place edit that should take effect without a gap.

### Check and replace a complete rule set

Use `CheckProposedRules<T>` for a preview. When ready to activate, call `TryReplaceRules<T>`. It takes its own snapshot and checks that snapshot, so changes made since a preview cannot bypass validation. A preview is optional.

```cs
var candidates = new[]
{
    new Rule {Key = "Eligibility", Code = "AGE", Expression = "age >= 16"},
    new Rule {Key = "Eligibility", Code = "INCOME", Expression = "income >= @Min"}
};

var thresholds = new { Min = 35000 };
var preview = engine.CheckProposedRules<Applicant>(candidates, thresholds);
Console.WriteLine(preview.IsValid);                            // True
Console.WriteLine(engine.ValidateAll(applicant, "eligibility")); // False, original rules

if (engine.TryReplaceRules<Applicant>(candidates, out var check, thresholds))
    Console.WriteLine(engine.ValidateAll(applicant, "eligibility", thresholds)); // True
else
    foreach (var item in check.Results)
        if (item.Error is { } error)
            Console.WriteLine($"{item.Code}  {error.Message}");
```

Both methods enumerate their input once per call and compile every candidate as a Boolean expression against the same `T`. The check includes advisories and never executes predicates. A constant `false` is valid. Runtime errors still require a fact to detect.

| Candidate batch | `TryReplaceRules<T>` outcome | Active rules |
| --- | --- | --- |
| All expressions compile | `true`, status `Passed` | All candidates with their initial states and the IDs in the returned report |
| One or more compilation errors | `false`, status `Error` with per-rule diagnostics | Unchanged |
| Empty | `false`, status `NoMatchingRules` | Unchanged |
| Invalid registration arguments or interrupted enumeration | Exception propagates | Unchanged |

Preview IDs are temporary. A successful checked replacement publishes the registrations from its own report in one write. Use `ClearRules()` for deliberate removal. The original `ReplaceRules` still accepts empty batches and skips compilation.

### Concurrency

You can share a kernel across threads. Each validation, check or listing reads one snapshot. An update during a call affects future calls. The current call finishes against its original registrations.

Writers publish complete snapshots. `AddRules`, `RemoveRules` and `ReplaceRules` each take effect as a unit. Two separate operations can be observed separately. A full replacement supersedes edits published before it. Prefer batches for large updates because changing registrations copies the rule list.

The kernel executes predicates outside the registration lock. Synchronize your own changes to shared facts, rule source objects or input collections. A snapshot protects the registered definitions and does not copy your facts.

## Nested groups

Version 3.2 adds immutable rule trees. Define logical branches in code and reuse the same group with different facts and parameters. No registration is needed.

```cs
IRuleGroupEngine groups = new Kernel();
var eligibility = RuleGroup.All(
    Rule.When("Age >= @MinimumAge"),
    RuleGroup.Any(Rule.When("Income >= 30000"), Rule.When("Age >= 65")),
    RuleGroup.Not(Rule.When("Name == null")));
var inputs = new { MinimumAge = 18 };
var checkedGroup = groups.CheckGroup<Applicant>(eligibility, inputs);
var decision = groups.ValidateGroupDetailed(applicant, eligibility, inputs);
Console.WriteLine(checkedGroup.IsValid); // True
Console.WriteLine(decision.Status);      // Failed
foreach (var leaf in decision.Results)
    Console.WriteLine($"{leaf.RuleId}  {leaf.Status}");

var evidence = RuleGroup.AtLeast(2, Rule.When("Age >= 18"),
    Rule.When("Income >= 30000"), Rule.When("Name != null"));
Console.WriteLine(groups.ValidateGroup(applicant, evidence)); // True
```

| Operator | Decision |
| --- | --- |
| `All(children)` | Every participating child passes. |
| `Any(children)` | At least one participating child passes. |
| `Not(child)` | Invert a single required decision. Errors and missing decisions stay unchanged. |
| `AtLeast(minimum, children)` | At least the requested number of direct children pass. Each subgroup counts once. |

- Each group requires at least one child. Null children and thresholds outside 1 through the number of children are rejected at construction.
- Disabled conditions are skipped. No enabled leaves gives `NoMatchingRules`. Warnings and information remain visible but cast no vote. An advisory-only group passes on its own and contributes no vote to a parent. Disabling a condition never reduces the threshold.
- `ValidateGroup` short-circuits and propagates exceptions it encounters. `ValidateGroupDetailed` visits every enabled leaf. A technical error in any visited branch takes precedence over the logical decision. Inspect `Children` for the tree or `Results` for the evaluated leaves in order. A false leaf can be part of a passing `Any` or `Not` branch.
- `CheckGroup<T>` checks every leaf, including disabled ones, without running predicates. A successful check confirms compilation only.
- Use `new RuleCondition(rule)` for a leaf with metadata. `RuleGroup.FromRules(document.Rules)` copies a nonempty list, including parsed JSON definitions, into an `All` group. `RuleGroup.FromEngine(engine, key)` captures matching registrations with their IDs. Both are snapshots. Rebuild the group after changes to the source. The 3.1 JSON schema continues to represent flat rule lists.

## Fluent definitions

Version 3.3 adds `RuleSet.For<T>()`. Each `Rule(code)` begins a new condition. Use a typed predicate for application logic or a string for externally defined expressions and named parameters.

```cs
var rules = RuleSet.For<Applicant>()
    .Rule("AGE").When(a => a.Age >= 18)
        .WithName("Minimum age").WithMessage("Must be at least 18.")
    .Rule("INCOME").When("Income >= @Minimum")
        .WithSeverity(RuleSeverity.Warning).WithKey("Eligibility")
    .Rule("FUTURE").When(a => a.Age >= 21).Enabled(false)
    .Build();

var values = new { Minimum = 45000 };
Console.WriteLine(rules.Check(values).IsValid); // True
Console.WriteLine(rules.Validate(applicant, values)); // False
foreach (var result in rules.ValidateDetailed(applicant, values).Results)
    Console.WriteLine($"{result.Code}  {result.Status}");
```

- `Build()` combines entries with `All`. Use `BuildAny()` or `BuildAtLeast(n)` for another root operator. Each `AddGroup(group)` inserts one subtree. `Rule.When<Applicant>(a => a.Age >= 18)` creates a typed leaf directly.
- A nonblank code and exactly one condition per fluent rule are required. Constructing a set snapshots its definitions. Use `Check` to verify strings and type compatibility before evaluating. A predicate exception is an evaluation error. Type mismatches appear as compilation errors.
- `RuleSet<T>` owns its tree. Passing an `IRuleGroupEngine` to `For<T>(engine)` shares the engine's expression cache. The tree is independent of its registered rules. Keys on tree leaves are diagnostic metadata.
- Typed predicates are ordinary `Func<T, bool>` delegates. They run directly and appear as `[typed predicate]` in reports. They bypass the expression cache and cannot be exported as JSON. Use stable codes to identify them. Avoid capturing mutable state when sharing definitions across threads or versions.

## Decision tables

A decision table maps an input to one or more **typed outputs**. Each row has an ID, conditions and a value. The hit policy decides how to combine matching rows. Use a rule set when you only need a pass/fail decision.

Both optional packages target .NET Standard 2.0. Choose one installation command. The JSON package includes the table API transitively. Neither package requires an ASP.NET Core host.

```sh
dotnet add package GSoulavy.RuleEngine.DecisionTables --version 4.0.0
dotnet add package GSoulavy.RuleEngine.DecisionTables.Json --version 4.0.0
```

### A shipping decision in C#

A UK order of at least 50 ships for free. A smaller UK order costs 4.99 to ship. Other destinations use the 14.99 fallback. The first row is more specific, so the order of rows matters.

| Row | Country | OrderTotal | Shipping cost |
| --- | --- | --- | ---: |
| FREE | UK | >= 50 | 0.00 |
| UK | UK | any | 4.99 |
| Default | any | any | 14.99 |

Paste this example into a console application's `Program.cs`.

```cs
using System;
using GSoulavy.RuleEngine.DecisionTables;

var shipping = DecisionTable.For<Order, decimal>()
    .WithName("ShippingCost")
    .WithVersion("1")
    .WithHitPolicy(HitPolicy.First)
    .Row("FREE")
        .WhenColumn("Country", "UK")
        .WhenColumn("OrderTotal", ">= 50")
        .Then(0m)
    .Row("UK").WhenColumn("Country", "UK").Then(4.99m)
    .WithDefault(14.99m)
    .Build();

var decision = shipping.EvaluateDetailed(new Order("UK", 50m));
Console.WriteLine(decision.Status);                 // Matched
Console.WriteLine(decision.Output);                 // 0
Console.WriteLine(decision.MatchedRows[0]);         // FREE
Console.WriteLine(decision.EvaluatedRows.Count);    // 1

public sealed record Order(string Country, decimal OrderTotal);
```

The remaining examples use the same `Order` type. Insert additional top-level statements before the record declaration. Put any new `using` directives at the top of the file.

### Defining rows

- `Row(id, priority: 0, enabled: true)` starts a row. IDs must be nonblank and unique ignoring case. `Then(value)` completes it. Supply at least one row. A row without conditions matches every input. A disabled row never matches.
- Conditions on a row are combined with AND. Column tests run first, followed by the other conditions in declaration order. A false test skips the rest of that row.
- `WhenColumn(name, condition)` reads a direct public property, ignoring case. Each column getter runs at most once per evaluation. Multiple tests on the same column form an intersection. An omitted test accepts any value. An explicit null tests for null.
- `When(x => ...)` accepts a C# predicate. `When("...")` uses the kernel's [expression syntax](#expressions-and-result-types), including optional `f.`, [named parameters](#named-parameters) and the compiled expression cache. `When(group)` accepts an existing `RuleGroup`, including `rules.Root` from a `RuleSet<T>`.
- `DecisionTable.For<TInput, TOutput>(engine)` accepts a shared `IRuleGroupEngine`. Omitting it creates a kernel. Evaluating a table leaves the kernel's registered rules alone.
- `Build()` snapshots the definitions. Reuse a built table across calls. Confine the mutable builder to one thread. Outputs, captured services and predicate closures are shared by reference. Prefer immutable outputs and thread-safe, side-effect-free predicates.

```cs
var offers = DecisionTable.For<Order, string>()
    .WithName("Offers")
    .WithHitPolicy(HitPolicy.Collect)
    .Row("DOMESTIC").When(x => x.Country == "UK").Then("Local delivery")
    .Row("BULK").When("orderTotal >= @Minimum").Then("Bulk discount")
    .Build();

var applied = offers.Evaluate(new Order("UK", 75m), new { Minimum = 60m });
Console.WriteLine(string.Join(", ", applied.Outputs)); // Local delivery, Bulk discount
```

### Hit policies and results

The policy names follow DMN terminology. The library uses its own table format.

| `HitPolicy` | When multiple enabled rows match |
| --- | --- |
| `Unique` (default) | Return `Conflict`, including when the outputs are equal. |
| `First` | Stop at the first match. Later rows are never invoked, even by `EvaluateDetailed`. |
| `Any` | Return one value if all outputs compare equal under `EqualityComparer<TOutput>.Default`. Otherwise return `Conflict`. Records are useful for value equality. |
| `Priority` | Return one highest-ranked output. Ties favor the earlier row. |
| `Collect` | Return every matching value, including duplicates, or aggregate the values. |
| `RuleOrder` | Return every matching value in row order. |
| `OutputOrder` | Return every matching value in priority order. Ties retain declaration order. |

For `Priority` and `OutputOrder`, lower integer row priorities win. To rank by outcome instead, call `.WithOutputPriority("urgent", "standard", "deferred")`. List distinct values from highest to lowest and include every row's output. The list takes precedence over row priorities.

Use `.WithHitPolicy(HitPolicy.Collect).WithAggregation(Aggregation.Sum)` for totals. `Sum`, `Count`, `Min` and `Max` accept `int`, `long`, `decimal` or `double` outputs. The aggregate uses the same type. Integer and decimal overflow or a non-finite double sum returns `Error`. Zero matches follow the same fallback rules as other policies, including for `Count`.

| `DecisionStatus` | What the caller receives |
| --- | --- |
| `Matched` | One or more values in `Outputs`. Zero, false and null can all be valid outputs. |
| `NoMatch` | No matching row and no fallback. `Outputs` is empty. |
| `Defaulted` | No matching row. The single output is the value supplied to `WithDefault`. |
| `Conflict` | `Unique` or `Any` was violated. No output is selected. |
| `Error` | An evaluated condition, getter or output operation failed. Evaluation stops without returning a partial decision or fallback. Cancellation propagates. |

`Output` requires exactly one value and throws otherwise. Use `Outputs` for multi-value policies and check `Status` before reading a single result. `HasOutput` means at least one value is available. Both evaluation methods report `Name`, `Version`, `HitPolicy`, `MatchedRows` in declaration order, `Elapsed` and an optional `Diagnostic`. `EvaluateDetailed` also records the ID, status and duration of each visited row in `EvaluatedRows`. Diagnostics can include exception messages. Keep them internal.

### Analyzing a table

```cs
var analysis = shipping.Analyze();
foreach (var issue in analysis.Diagnostics)
    Console.WriteLine($"{issue.Issue} {string.Join(", ", issue.RowIds)} {issue.Message}");
```

The shipping example reports an intentional overlap between FREE and UK. It is valid under `First`. Changing the policy to `Unique` would also report a conflict.

`Analyze(parameters)` checks expressions, including disabled rows, without running input getters or predicates. For enabled column tests it considers boundary values, the spaces between them, nullable values and combinations across columns. It assumes the properties can vary independently. The report distinguishes two questions.

- **IsValid** is false for an invalid expression, a contradictory row or a proven hit-policy conflict. Duplicates, overlaps, rows shadowed by earlier `First` matches and gaps without a fallback are advisory. Overlap and conflict diagnostics give a witness set of rows.
- **IsComplete** is false if there are unchecked conditions, compilation errors or a combination limit. Expressions, typed predicates and external rule groups receive `UnverifiedCondition`. Static analysis does not infer their possible outcomes. The cross product is bounded to 32,768 combinations and a work budget of one million row and cell checks. `AnalysisLimit` means the column scan was skipped. Use simulation to check representative inputs.

### JSON decision tables

Install `GSoulavy.RuleEngine.DecisionTables.Json` for reading, writing and checked reloading. Its [schema](https://github.com/gsoulavy/RuleEngine/blob/master/GSoulavy.RuleEngine.DecisionTables.Json/decision-table.schema.json) is packed at `schemas/decision-table.schema.json`. This format is independent of [JSON rule sets](#json-rule-configuration).

Save the equivalent shipping table as `shipping.json`.

```json
{
  "schemaVersion": 1,
  "name": "ShippingCost",
  "version": "1",
  "hitPolicy": "First",
  "defaultOutput": 14.99,
  "columns": [
    { "name": "Country", "type": "string" },
    { "name": "OrderTotal", "type": "decimal" }
  ],
  "rows": [
    { "id": "FREE", "conditions": { "Country": "UK", "OrderTotal": ">= 50" }, "output": 0 },
    { "id": "UK", "conditions": { "Country": "UK" }, "output": 4.99 }
  ]
}
```

```cs
using GSoulavy.RuleEngine.DecisionTables.Json;

var json = System.IO.File.ReadAllText("shipping.json");
var parsed = JsonDecisionTable.Parse<Order, decimal>(json);
var cost = parsed.Evaluate(new Order("UK", 49m)).Output; // 4.99
var serialized = parsed.ToJson();
```

- Required fields are `schemaVersion` (1), `name` and a nonempty `rows` array. Each row requires `id` and `output`. Unknown or duplicate fields, duplicate IDs, type mismatches and unknown columns are rejected. Optional `$schema` is editor metadata. The loader never retrieves it.
- `version` is an opaque string required for publication to history. `hitPolicy` defaults to `Unique`, `aggregation` to `None`. `outputPriority` takes an array of ranked values. Policy and aggregation names use the exact casing shown above. Each row may set `priority` and `isEnabled`.
- Declare each property used in `conditions` in `columns`. Supported types are `string`, `bool`, `int`, `long` and `decimal`, including nullable properties. String equality is ordinal and case-sensitive. Numeric cells accept invariant literals and comparisons with `=`, `==`, `!=`, `<`, `<=`, `>` or `>=`. Use a decimal point and no thousands separators or exponent. An array such as `[">= 10", "< 50"]` applies both tests.
- A row can also include `"expressions": ["OrderTotal >= @Minimum"]`. Only use expressions from trusted authors and follow the [expression restrictions](#trust-and-expression-restrictions). Literal column values are never concatenated into executable expressions.
- `Parse` checks the structure, columns and typed outputs. Call `Analyze(parameters)` to check expression bindings. `ToJson()` serializes cell and expression rows, including disabled rows. It throws `NotSupportedException` for C# predicates and external rule groups. Use JSON-compatible output types with camel-case properties.

### Simulation, activation and rollback

```cs
var history = new DecisionTableHistory<Order, decimal>("ShippingCost");
var reload = history.ReloadJsonFile("shipping.json");
if (!reload.Succeeded)
    throw new InvalidOperationException(reload.Error);

var current = history.Active!;
var proposed = DecisionTable.For<Order, decimal>()
    .WithName("ShippingCost").WithVersion("2").WithHitPolicy(HitPolicy.First)
    .Row("FREE").WhenColumn("Country", "UK").WhenColumn("OrderTotal", ">= 75").Then(0m)
    .Row("UK").WhenColumn("Country", "UK").Then(4.99m)
    .WithDefault(14.99m).Build();

var inputs = new[] { new Order("UK", 60m), new Order("UK", 80m) };
var impact = current.Compare(proposed, inputs);
Console.WriteLine(impact.ChangedDecisionCount); // 1
Console.WriteLine(impact.Proposed.RowHits["FREE"]); // 1

if (history.TryPublish(proposed, out var check))
    history.TryActivate("1", out var rollbackCheck);
```

`Simulate(inputs)` returns per-input results, status counts and row hit counts. `Compare` evaluates both tables on each input before advancing the sequence. `ChangedIndices` lists zero-based positions where the status or ordered outputs changed. Both methods accept named parameters and cancellation. Comparison accepts separate `proposedParameters`. Predicates and getters run during simulation, so keep them free of side effects.

`ReloadJson` and `ReloadJsonFile` parse, analyze and publish a complete revision. File input is strict UTF-8. Supply the same parameter types used during evaluation. A read failure, malformed document, wrong name, reused version or failed analysis leaves the previous revision active. Inspect `Succeeded`, `Error` and `Analysis`. Incomplete analysis alone does not block publication. To require complete static coverage, parse first and check both flags and any `MissingCoverage` diagnostic before publishing.

History is in memory and retains all published versions. Names and versions are case-sensitive. Read `Active` once per request to capture a consistent snapshot. It is null until first publication. `GetVersions()` returns a snapshot in publication order. Direct `TryPublish` throws for a duplicate version or wrong table name. `TryActivate` rechecks the stored table with the supplied parameters and throws for an unknown version.

### Named tables in a Minimal API

Use the host's keyed services to register multiple tables of the same type. The following example uses the `shipping` table above in an ASP.NET Core application. Only the selected output is returned to the client.

```cs
builder.Services.AddKeyedSingleton("shipping", shipping);
var app = builder.Build();
app.MapPost("/shipping", (Order order,
    [FromKeyedServices("shipping")] DecisionTable<Order, decimal> table) =>
{
    var decision = table.Evaluate(order);
    return decision.Status switch
    {
        DecisionStatus.Matched or DecisionStatus.Defaulted => Results.Ok(decision.Output),
        DecisionStatus.NoMatch => Results.UnprocessableEntity(),
        _ => Results.Problem(statusCode: 500)
    };
});
```

To share the kernel cache, call `AddRuleEngine()` from the optional dependency injection package and use a keyed factory that passes `services.GetRequiredService<IRuleGroupEngine>()` to `DecisionTable.For`. For reloadable tables, register the history and read its active revision inside the endpoint.

## Dependency injection and ASP.NET Core

Version 3.4 introduces two optional packages. Install the one that fits your host. Keep package versions aligned.

| Package | Use |
| --- | --- |
| `GSoulavy.RuleEngine.DependencyInjection` | Register a shared kernel and typed rule sets in an `IServiceCollection`. Requires a DI provider such as Microsoft.Extensions.DependencyInjection in your host. |
| `GSoulavy.RuleEngine.AspNetCore` | Add Minimal API endpoint filters on .NET 10 or later. Includes the dependency injection package transitively. |

### Service registration

Add `using Microsoft.Extensions.DependencyInjection;` to a host that has a service collection. Configure the kernel before registering typed sets. With the JSON package installed, the initializer can call `kernel.ReloadJsonFile<Applicant>(path, parameters)` and check `Succeeded`. If initial configuration is mandatory, throw when it fails and resolve the kernel at startup.

`AddRuleEngine()` registers one singleton `Kernel` per service provider. The `IKernel`, `IRuleEngine`, `IParameterizedRuleEngine` and `IRuleGroupEngine` aliases share its registrations and cache. `AddRuleSet<T>` uses the shared evaluator and also registers the engine with defaults if necessary. These methods preserve earlier registrations. The initializer runs on first resolution. Keep singleton predicates independent of scoped services and request data.

### Minimal API example

In a .NET 10 or later web project, install the web integration.

```sh
dotnet add package GSoulavy.RuleEngine.AspNetCore --version 4.0.0
```

Use this standalone `Program.cs` with the Web SDK and implicit usings enabled.

```cs
using GSoulavy.RuleEngine;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRuleEngine(options =>
{
    options.ExpressionCacheCapacity = 500;
    options.CaseSensitiveRuleKeys = false;
    options.Initialize = kernel => kernel.AddRule(new Rule
    {
        Key = "Eligibility", Code = "AGE", Expression = "Age >= @Min",
        FailureMessage = "The applicant must be at least 18."
    });
});
builder.Services.AddRuleSet<Applicant>(rules => rules
    .Rule("INCOME").When(a => a.Income >= 30000)
    .WithMessage("The minimum income is 30000.").Build());

var app = builder.Build();
app.MapPost("/apply", (Applicant applicant) => Results.Ok(applicant))
    .WithRuleValidation<Applicant>("eligibility", _ => new { Min = 18 })
    .WithRuleSetValidation<Applicant>();
app.Run();

public sealed record Applicant(string? Name, int Age, int Income);
```

- `WithRuleValidation<T>` checks the current registered rules with `ValidateAllDetailed`. Supply a key to select a group. A successful reload affects future requests.
- `WithRuleSetValidation<T>` checks the singleton `RuleSet<T>`. Both filters accept an optional parameter factory receiving the current `HttpContext`. The handler must have exactly one argument declared as `T`.
- Successful validation continues to the next filter or handler. A business failure returns HTTP 400 validation problem details. For example, posting `{"name":"Sam","age":17,"income":42000}` gives an `errors.AGE` entry. Duplicate codes retain all messages. Missing codes and composite failures use `$` as a fallback. Only direct required failures of a root `All` expose messages from a typed set. Review all public codes and messages for suitability.
- Advisory failures alone allow the request through. Missing active rules or a technical rule error returns HTTP 500 with a generic title. These responses omit expressions, exceptions and internal diagnostics.

## Simulation and version history

Version 3.5 lets you evaluate a proposed revision on representative inputs before you activate it. You can start with a fluent definition, a snapshot of registered rules, or a named JSON document.

```cs
var current = new RuleSetVersion<Applicant>("Eligibility", "v1",
    RuleSet.For<Applicant>().Rule("INCOME").When(a => a.Income >= 30000).Build());
var proposed = new RuleSetVersion<Applicant>("Eligibility", "v2",
    RuleSet.For<Applicant>().Rule("INCOME").When("Income >= @Limit")
        .WithMessage("Below the proposed minimum.").Build());
var samples = new[]
{
    new Applicant("Alex", 30, 29000),
    new Applicant("Lee", 29, 32000),
    new Applicant("Mina", 31, 37000)
};
var limits = new { Limit = 35000 };
var history = new RuleSetHistory<Applicant>("Eligibility");
history.TryPublish(current, out var initialCheck);

var trial = proposed.Simulate(samples, limits);
var impact = current.Compare(proposed, samples, proposedParameters: limits);
Console.WriteLine(trial.PassedCount);          // 1
Console.WriteLine(impact.Current.PassedCount); // 2
Console.WriteLine(impact.NewlyFailedCount);    // 1
foreach (var change in impact.Changes)
    Console.WriteLine($"{change.Index}  {change.Current.Status} -> {change.Proposed.Status}");

// Approval is an application decision. Here we demonstrate activation and rollback.
if (history.TryPublish(proposed, out var checkedProposal, limits))
{
    var active = history.Active!;
    Console.WriteLine(active.Rules.Validate(samples[1], limits)); // False
    history.TryActivate("v1", out var rollbackCheck);
    Console.WriteLine(history.Active!.Rules.Validate(samples[1])); // True
}
```

### Reading an impact report

In this example only Lee changes from passed to failed. `Simulate` runs one revision. `Compare` enumerates the inputs once and runs the current and proposed definitions on each fact in that order. Supply `parameters` for both sides or override the proposed values with `proposedParameters`. Both methods accept a cancellation token.

| Result | Meaning |
| --- | --- |
| `Current`, `Proposed` | Each simulation records its name, revision label, ordered detailed results, total, passed, failed, error and no-match counts. |
| `PassRate`, `PassRateDelta` | Passed divided by **all** inputs, or zero for an empty sample. Delta is proposed minus current. Multiply by 100 for percentage points. |
| `Changes` | Every changed overall status, including technical errors or missing matches. Each entry includes the zero-based input index and both result trees. |
| `NewlyPassedCount`, `NewlyFailedCount` | Failed to passed and passed to failed respectively. `ChangedDecisionCount` sums these two counts. Errors and missing matches are excluded. |

Simulation runs real predicates and fact getters. Use side-effect-free definitions and stable inputs. It can warm a shared cache but does not publish rules. The reports retain detailed result trees for each input, so process large samples in batches. Compare individual leaves in `Results` to see changes that leave the overall status unchanged.

### Recording and restoring a revision

- `RuleSetVersion<Applicant>.FromEngine(groupEngine, name, version, key)` freezes a nonempty registration snapshot as an `All` group. Omit the key to include every key. `JsonRuleSet.Parse(json).ToVersion<Applicant>()` also snapshots an `All` group and requires both `name` and `version`. Editing the JSON document afterwards leaves that version unchanged.
- A history is an in-memory collection for one name. `Active` starts null. `TryPublish` checks all conditions, stores a successful revision and switches the active reference atomically. `TryActivate` rechecks a stored version before switching back. A failed check returns false with diagnostics and leaves the active revision and history unchanged. Supply runtime parameter values again when evaluating.
- Names and labels use exact ordinal matching. A name mismatch throws `ArgumentException`. Publishing an existing label throws `InvalidOperationException`. Looking up or activating an unknown label throws `KeyNotFoundException`. `GetVersions()` returns a snapshot in publication order. Rollback keeps later versions available.
- Read `Active` once per operation to keep a consistent revision. Switching a history affects its readers only. It leaves kernel registrations and previously resolved DI rule sets unchanged. The history retains every published revision for its lifetime. Persist trusted JSON documents in your own storage for cross-process use.

## JSON rule configuration

Install `GSoulavy.RuleEngine.Json` and add `using GSoulavy.RuleEngine.Json;` at the top of the [quick start](#quick-start). Keep the same `engine` and `Applicant` type. Save the following document as `rules.json` in the application's working directory.

```json
{
  "schemaVersion": 1,
  "name": "LoanEligibility",
  "version": "2026.12",
  "rules": [
    {
      "key": "Eligibility",
      "code": "MINIMUM_AGE",
      "name": "Minimum age",
      "expression": "age >= @MinimumAge",
      "failureMessage": "Applicant must meet the minimum age."
    },
    {
      "key": "Eligibility",
      "code": "INCOME",
      "expression": "f.Income >= 30000",
      "severity": "Warning",
      "failureMessage": "Review the applicant's income."
    },
    {
      "key": "Eligibility",
      "code": "FUTURE_LIMIT",
      "expression": "Income >= 50000",
      "isEnabled": false
    }
  ]
}
```

### Load and validate

`ReloadJsonFile<T>` reads a UTF-8 file with or without a byte order mark. For an existing JSON string, call `engine.ReloadJson<Applicant>(json, limits)`. Either method checks the **entire** document against `T` before replacing all registered keys together.

```cs
var limits = new { MinimumAge = 18 };
var load = engine.ReloadJsonFile<Applicant>("rules.json", limits);

if (load.Succeeded)
{
    Console.WriteLine($"{load.Name} {load.Version} loaded");
    var decision = engine.ValidateAllDetailed(applicant, "eligibility", limits);
    foreach (var failure in decision.Failures)
        Console.WriteLine($"{failure.Code}  {failure.FailureMessage}");
}
else if (load.Error is { } error)
{
    Console.WriteLine(error.Message);
}
else if (load.Report is { } check)
{
    foreach (var item in check.Results)
        if (item.Error is { } problem)
            Console.WriteLine($"{item.Code}  {problem.Message}");
}
```

Sam is 17, so the example reports `MINIMUM_AGE`. The income warning passes and the disabled rule does not run. Supply named parameters when loading to check bindings and again when evaluating to provide the current values. Use the same parameter names and types. The engine stores only the definitions.

| Outcome | `JsonReloadResult` | What readers see |
| --- | --- | --- |
| Missing or unreadable file, invalid UTF-8 | `Succeeded` is false, `Error` holds the read or decoding exception | Previous rules and IDs |
| Invalid JSON, unsupported format or empty list | `Succeeded` is false, `Error` is a `JsonException` | Previous rules and IDs |
| Any compilation error, including a missing parameter | `Succeeded` is false, `Report` contains all check results | Previous rules and IDs |
| Every expression compiles as Boolean | `Succeeded` is true, `Report` contains the activated IDs | One complete replacement with fresh IDs |

`Name` and `Version` identify the proposed document once it parses, even when compilation fails. A failed first load leaves a new engine empty. Check `Succeeded` before serving requests that require rules. Invalid API arguments such as a null engine or conflicting parameter names throw. A check compiles disabled rules and advisories too. It never runs a predicate, so a data-dependent error can still occur during evaluation.

**Use trusted configuration.** JSON expressions have the same capabilities and [restrictions](#trust-and-expression-restrictions) as rules supplied in code. Restrict write access to the file. Keep runtime values in parameters and review diagnostic messages before logging them.

### Document format

The [JSON Schema](https://github.com/gsoulavy/RuleEngine/blob/master/GSoulavy.RuleEngine.Json/rules.schema.json) is also included at `schemas/rules.schema.json` in the JSON package. An optional `$schema` string can point your editor to a local copy. The loader never retrieves that URL.

| Field | Behavior |
| --- | --- |
| `schemaVersion` | Required integer `1`. Other versions are rejected. |
| `name`, `version` | Optional strings identifying your rule set and its revision. The application decides which revision to load. The engine does not compare revision numbers. |
| `rules` | Required nonempty array in registration order. Repeated keys, codes and identical rules are allowed. Use `ClearRules()` for an intentional reset. |
| `expression` | Required nonblank string on every rule. The usual [case sensitivity](#case-sensitivity) and parameter binding rules apply. |
| `key`, `code`, `name`, `failureMessage` | Optional strings on a rule. Omitted or null values remain unset. |
| `severity` | Exactly `"Error"` (default), `"Warning"` or `"Information"`. Numeric values are rejected. |
| `isEnabled` | Boolean, defaults to `true`. A valid all-disabled set loads and produces `NoMatchingRules` during validation. |

JSON property names are case-sensitive. Unknown or duplicate properties, comments, trailing commas and null rule entries are rejected. The loader never resolves CLR types from the document. Use the [named parameter](#named-parameters) syntax inside expression strings.

### Preview, edit and serialize

`JsonRuleSet.Parse` checks the document structure. The editable `Rules` list contains `JsonRule` objects, each derived from `Rule` with an `IsEnabled` property. Use the core preview method to check expressions without affecting the active engine.

```cs
var document = JsonRuleSet.Parse(System.IO.File.ReadAllText("rules.json"));
var limits = new { MinimumAge = 18 };
document.Rules[2].IsEnabled = true;
document.Version = "2027.01";
var preview = engine.CheckProposedRules<Applicant>(document.Rules, limits);

if (preview.IsValid)
{
    string edited = document.ToJson();
    var activated = engine.ReloadJson<Applicant>(edited, limits);
    Console.WriteLine(activated.Succeeded); // True
}
```

To export rules registered in code or edited with rule management, capture a single snapshot.

```cs
engine.SetRuleEnabled(ageId, false);
var snapshot = JsonRuleSet.FromEngine(engine, name: "Eligibility", version: "1.0");
string json = snapshot.ToJson();
var restored = new Kernel();
var reload = restored.ReloadJson<Applicant>(json);
Console.WriteLine(reload.Succeeded);                // True
Console.WriteLine(restored.GetRules()[0].IsEnabled); // False
```

Export preserves order, duplicates, exact expression strings, keys, metadata and enabled states. Registration IDs, facts, parameter values and compiled delegates stay out of the document. The kernel holds registrations only, so supply the document name and revision on export or retain the parsed document. Both `Parse` and `ToJson` throw `JsonException` for malformed document structures, including an empty rule list.

### Watch a file

Call `WatchJsonFileAsync<T>` for optional automatic reload. It attempts the first load immediately, then polls the file at the supplied interval. This example runs for five seconds. In a service, use the host's stopping token.

```cs
using var stop = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(5));
try
{
    await engine.WatchJsonFileAsync<Applicant>(
        "rules.json",
        TimeSpan.FromSeconds(1),
        result => Console.WriteLine(result.Succeeded
            ? $"Loaded {result.Name} {result.Version}"
            : "Reload failed. Keeping the previous rules."),
        stop.Token,
        new { MinimumAge = 18 });
}
catch (OperationCanceledException) when (stop.IsCancellationRequested)
{
    // The last successful set remains available.
}
```

- The watcher resolves the path once and reads the complete file on each poll. Unchanged text skips compilation and preserves IDs. An unchanged invalid document is reported once.
- A continuous read failure generates one notification. When the file becomes readable, the watcher checks it again. Use `ReloadJsonFile<T>` to force an immediate recheck outside a watch loop.
- Each loop completes its check and synchronous callback before waiting for the next poll. Keep the callback short. An exception from it faults the task. Cancel and await the task to stop watching.
- Give one writer responsibility for the rule set. A full replacement supersedes earlier edits. To avoid exposing an intermediate file, write the complete document to a temporary file in the same directory and rename it over the destination in one operation.

## Caching

Each kernel holds up to **256 compiled delegates** by default. Choose a different positive capacity when constructing it. An entry is identified by the exact expression text, fact type `T`, result type `TR` and parameter shape. Two rule keys can share a delegate. Differences in whitespace, casing or the optional prefix produce separate entries. For example, `age >= 18` and `f.Age >= 18` compile separately.

For objects the shape is the runtime type. For dictionaries it consists of the case-insensitive names and value types, independent of entry order. Changing a threshold from `30000` to `35000` reuses the compilation. Changing its type can trigger a new one. The cache stores no supplied values. A parameterized `Compile` returns a function bound to that call's arguments.

For a loop over many facts, call `Compile` once and invoke the returned function to skip repeated lookups.

```cs
var cached = new Kernel(expressionCacheCapacity: 512);
Func<Applicant, bool> isAdult = cached.Compile<Applicant, bool>("age >= 18");
Console.WriteLine(isAdult(applicant));                  // False
Console.WriteLine(isAdult(applicant with {Age = 21})); // True
Console.WriteLine(cached.Validate(applicant, "age >= 18"));   // False

var stats = cached.GetCacheStatistics();
Console.WriteLine($"{stats.Count} cached, {stats.Hits} hit, {stats.Misses} miss");
// 1 cached, 1 hit, 1 miss
```

The cache holds delegates only. Each invocation reads its current fact. Removing, updating or clearing registrations does not flush the cache. When capacity is reached, the next successful compilation evicts the least recently used entry. A delegate you already hold remains usable after eviction.

### Reading cache statistics

`GetCacheStatistics()` returns a read-only snapshot for the lifetime of one kernel.

| Member | Meaning |
| --- | --- |
| `Capacity`, `Count` | Configured limit and current number of successfully compiled entries |
| `PendingCount` | Entries waiting for compilation to finish |
| `Hits` | Lookups that found a compiled delegate or shared an existing pending compilation |
| `Misses` | Lookups that started a new compilation, including unsuccessful attempts |
| `CompilationFailures` | Failed compilations. These are retried on the next lookup. |
| `Evictions` | Compiled entries removed to make room for other successful compilations |

Calling an already obtained delegate directly does not perform a cache lookup. Runtime exceptions do not evict the delegate or increase `CompilationFailures`.

## Upgrading

### From 3.5 to 4.0

The original four packages keep their existing APIs and do not depend on the table packages. Existing rule documents still use schema version 1. Install the appropriate decision table package to opt in. Align direct RuleEngine package references at 4.0.0.

### From 3.1 through 3.5

The existing registration APIs and JSON schema version 1 remain compatible. The newer APIs are additive. Use `Kernel` or `IRuleGroupEngine` for group methods. Use `RuleSet<T>` for reusable typed definitions. Align direct package references with the version of the optional integrations you install.

### From 3.0 to 3.1

Existing rules and engines keep their contracts. The optional `IRuleState` interface lets a new registration start disabled. `Rule` still starts enabled. Add `GSoulavy.RuleEngine.Json` only in projects that read or write JSON rules. If your project already references the core package directly, update that reference to 3.1.0 as well.

### From 2.0 to 3.0

**Breaking change for escaped properties.** A bare `@Name` now denotes a required parameter. If a 2.0 expression used `@Name` for a fact property, use `Name` or `f.@Name` instead. Quoted strings remain literal. Run `CheckRules<T>` with the expected parameters to find missing bindings before evaluating stored rules.

The existing `IRule`, `IKernel` and `IRuleEngine` contracts are unchanged. Metadata is optional and existing rules default to `RuleSeverity.Error`. Use `Kernel` or `IParameterizedRuleEngine` for the new overloads.

### From 1.x

- **Review keys that differ only by case.** In 2.0, a lookup or removal for `sales` also matches `Sales` by default. If those groups must remain separate, construct the kernel with `new Kernel(caseSensitiveRuleKeys: true)` before loading the rules.
- **The `f.` prefix remains optional.** Keep stored prefixes or use direct property names in new rules. Avoid global replacements that could change string literals or references inside nested predicates.
- **Empty groups fail validation.** Earlier versions could return `true` from `ValidateAll` when no rules matched. Use `NoMatchingRules` to distinguish this case from an ordinary failure.
- **Exceptions propagate directly.** Code that previously caught `TargetInvocationException` around evaluation should handle the underlying exception or use a detailed report.
- **Expression restrictions apply on compilation.** Run `CheckRules<T>` on stored expressions and review any errors before deploying them.
- **Nullable annotations describe the contract.** Keys may be null. Expressions must contain text. Custom implementations of `IKernel` can retain their existing methods.
- **Detailed validation can execute more rules.** Keep using Boolean validation when you rely on early exit, especially if fact getters can throw or have side effects.

## Development

The core, JSON, dependency injection and both decision table packages target `netstandard2.0`. The ASP.NET Core package targets `net10.0` and references the ASP.NET Core shared framework. The tests use xUnit v3 with Microsoft.Testing.Platform. Run these commands from the repository root.

```sh
dotnet restore GSoulavy.RuleEngine.sln
dotnet build GSoulavy.RuleEngine.sln -c Release --no-restore --warnaserror
dotnet test --solution GSoulavy.RuleEngine.sln -c Release --no-build
dotnet pack GSoulavy.RuleEngine.sln -c Release --no-build
```

The .NET 10 SDK builds and runs the `net10.0` tests. With the .NET 11 SDK, install both runtimes to run the full suite, or add `-f net10.0` or `-f net11.0` to the test command to select one runtime.

### CI and releases

Pushes and pull requests targeting `master` run the build and tests on Windows and Linux. CI audits direct and transitive packages, treats warnings as errors, tests .NET 10 and 11, and archives all six NuGet packages from the Linux build.

Publishing a GitHub release runs the same checks. The release workflow accepts a three-part version with an optional `v` prefix and prerelease suffix, such as `3.1.0` or `v3.1.0-rc.1`. A local `dotnet pack` only creates packages.

After verification, the publish job uses [NuGet Trusted Publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing). It checks for all six files before pushing core, rule JSON, dependency injection, ASP.NET Core, decision tables and table JSON in that order. Retries skip duplicate versions. Only this job has `id-token: write`. The [NuGet login action](https://github.com/NuGet/login) exchanges a GitHub Actions OIDC token for a short-lived API key immediately before the push. The workflow does not read a stored `NUGET_API_KEY` secret.

**Before publishing 4.0 for the first time**, extend the [NuGet.org Trusted Publishing policy](https://www.nuget.org/account/trustedpublishing) named `rule-engine-release` to include `GSoulavy.RuleEngine.DecisionTables` and `GSoulavy.RuleEngine.DecisionTables.Json` alongside the existing four IDs. Allow creation of these packages for the first push, then limit all six exact IDs to new versions. The table shows the intended settings after publication.

| Setting | Value |
| --- | --- |
| NuGet owner and login | `gsoulavy` |
| GitHub repository owner | `gsoulavy` |
| Repository | `RuleEngine` |
| Workflow file | `release.yml` |
| GitHub environment | Leave blank |
| Scope | Push only new package versions |
| Glob Patterns and Packages | `GSoulavy.RuleEngine`, `GSoulavy.RuleEngine.Json`, `GSoulavy.RuleEngine.DependencyInjection`, `GSoulavy.RuleEngine.AspNetCore`, `GSoulavy.RuleEngine.DecisionTables`, `GSoulavy.RuleEngine.DecisionTables.Json` |

## License

[MIT](https://github.com/gsoulavy/RuleEngine/blob/master/LICENSE)

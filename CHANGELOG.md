# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).
This project uses [Nerdbank.GitVersioning](https://github.com/dotnet/Nerdbank.GitVersioning)
(`3.1.0-alpha.{height}`), so the version auto-increments with each commit on `main`.
Changes accumulate under **[Unreleased]** until a version is cut, at which point they move
under a dated version heading.

## [Unreleased]

<!-- Add entries under one of: Added, Changed, Deprecated, Removed, Fixed, Security -->

### Fixed

- `Session.Reset()` of a .NET workspace session discards the pending edits of an object that the session
  created, on the Local and on the Remote adapters, which share the session. Before, an edit of such an object
  stayed pending when a `Session.Checkpoint()` came between the edit and the reset, and when the edit repeated
  one that an earlier reset had discarded: the role kept the edited value.
- A .NET workspace session raises `Session.OnChange` for a pull after it has applied the whole pull, on the
  Local and on the Remote adapters. Before, the events came while the pull was being applied: a handler that
  read an object that the same pull added to the session got the exception `Strategy is not in Session.`
- `Session.Reset()` leaves an object that was pushed and not yet pulled as it is: the object keeps the pushed
  values until the pull. Before, the reset made such an object show its values from before the push when the
  object was in the change set, for example because a pull changed a role that refers to it.
- After `Session.Reset()`, `Session.Checkpoint()` compares with the restored values. Before, it compared with
  the discarded edits when an earlier checkpoint had seen them: after a later pull, the change set left out a
  role to which the pull brought the value of a discarded edit and held the other roles of those edits.
- After `Strategy.Reset()` on one object, `Session.Checkpoint()` compares with the restored values as well,
  also when a pull follows the reset without a checkpoint in between. Before, the change set after a later
  pull of that object held the roles of the discarded edits and left out a role to which the pull brought the
  value of a discarded edit.
- `Session.Reset()` takes no checkpoint. The next `Session.Checkpoint()` therefore still reports what the
  session collected before the reset, such as an object that it created. Before, the reset took a checkpoint
  of its own and that change set was lost.
- A reset in a handler of `Session.OnChange` takes the edited object out of the next push, through
  `Session.Reset()` and through `Strategy.Reset()`, on the Local and on the Remote adapters. Before, the
  session queued the object after the handler had run, so the object stayed listed for that push: the push
  had a version error when another session had changed the object in the meantime.

## [3.1.16] - 2026-12-13

### Changed

- When the SqlClient and Npgsql adapters prefetch a role of an object of a class that
  `DefaultCacheFactory.ExcludedClasses` leaves out of the cache, a read of the role afterwards uses what the
  prefetch read. Previously such a read sent a statement for that object.
- When the SqlClient and Npgsql adapters prefetch a one-to-many role that they keep in a column of a class table,
  they cache the role as empty for each object that holds no object in it. Previously they cached nothing for such
  an object, and a read of the role afterwards sent a statement for that object alone.
- For the objects whose records it brings into its connection, a pull of the Local workspace adapter reads the
  roles per class. Roles that the user may read on the same objects of a class share one prefetch. Previously the
  pull read the roles object by object.
- For each collection, a pull of the Local workspace adapter prefetches the roles `SecurityTokens` and
  `Revocations` of the objects that it collects. Previously the SqlClient and Npgsql adapters read them in two
  statements for each object.
- The JSON API refuses a pull in `l` with HTTP 400 when an object type or relation uses an unknown model tag
  or a tag of the wrong kind. The type of a pull by id, an extent or an `InstanceOf` predicate must have a
  class in the workspace, including when a parameter supplies the type for `InstanceOf`. A select's `OfType`
  can name any class or interface in the model. HTTP 400 also applies to a `Like`, `Between`, `GreaterThan` or
  `LessThan` without a role, an `Equals` on a role or association that holds several objects, a `Contains` on
  one that holds one object, or an `Exists` with a parameter. The body names what the server refused, also
  outside the environment `Development`. Most of these pulls got HTTP 500 before. A pull of a type outside the
  workspace was answered without its objects, and an `Exists` with a missing argument was left out. The Local
  workspace adapter throws a `NotSupportedException` when it evaluates an `Exists` with a `Parameter`. It
  omits the predicate when the arguments dictionary lacks the parameter or a dependency. A pull by an id that
  names no object answers nothing, where the JSON API answered HTTP 500 and the Local adapter threw an
  `Exception`. In a pull by id, a to-one select that reaches no object ends the results of the pull and keeps
  the results before it; the next result failed with an `ArgumentNullException`. A select leaves out a branch
  that reaches no object, where the Local adapter threw an exception. The Local adapter pages the objects that
  a pull may return, as the JSON API does: it paged first and then left out the objects of a class outside the
  workspace and the objects that a mask hides, so a page could hold fewer objects than `Take`. Its records
  leave out of a role the objects that a pull leaves out, where reading such a role threw
  `Strategy is not in Session.`, and a push changes a role of an object from the database that holds several
  objects only by the objects that the session added to it or removed from it, so it keeps the objects that a
  record leaves out. In `Allors.Database.Workspace`, `IAccessControl` has the new members `HasMask`, which
  another implementation of `IAccessControl` has to add, and `HasCachedAccessControlList`, which answers
  `false` unless an implementation overrides it. `SelectExtension.Get` and both `NodeExtensions.Resolve` take
  the `include` of the pull, without a default, and `ExtentAccess`, `PullDependencies` and
  `SelectExtension.PrefetchAssociations` are new. `InvalidRequestException`, `ExceptionHandler.StatusCode`,
  and the constructor of `FromJson` and the overload of `Extensions.FromJson` that take the classes of the
  workspace are new as well (GHSA-x5g2-qgqw-f729).

### Fixed

- On the SqlClient adapter `AddContainedIn` with an `IEnumerable<IObject>` sends the ids of the objects as one
  table-valued parameter, of the table type for objects that `Init` already creates, where it wrote every id
  into the statement. SQL Server took longer as the list grew, most of all for a negated filter, and could not
  produce a query plan for a list of 99,999 objects. The text of the statement no longer changes with the list,
  and an extent over an interface sends the list once for all its classes.
- On the SqlClient and Npgsql adapters `AddNot().AddContainedIn` with an `IEnumerable<IObject>`, on a
  one-to-many role or on the association of a many-to-one role that the adapters keep in a column of a class
  table, leaves out an object when one of its related objects is in the list. The adapters tested each related
  object on its own and returned such an object when another of its related objects was not in the list.
- On the SqlClient and Npgsql adapters the prefetch of a to-one association with a nested policy returns when
  its transaction already knows that an object has no such association: from a read, from the removal of the
  role or, for a one-to-many relation type, from an earlier prefetch of the association. It threw a
  `NullReferenceException`, for a one-to-one or one-to-many relation type that the adapters keep in a column
  of a class table.
- On the SqlClient and Npgsql adapters the prefetch of a composite role with a rule without a nested policy loads
  the references of the role objects in one command, also for a role that the cache of the database already holds.
  For such a role it loaded none, so that a transaction that did not hold the role objects yet sent a command at
  the read of the role of each object.
- On the SqlClient and Npgsql adapters `AddContains` under `AddNot`, along the association of a many-to-one
  role, leaves out exactly the objects whose association holds the given object. The adapters tested each
  object of the association on its own: they left out the objects whose association was empty, and returned an
  object when another object of its association was not the one given. Under `AddNot`, inside an `AddAnd` or
  an `AddOr`, `AddContainedIn` with an `IEnumerable<IObject>` tests whether any related object is in the list.
  This applies along a one-to-many or a many-to-many role and along the association of a many-to-one or a
  many-to-many role. The surrounding predicates combine and negate that answer. Previously, a second related
  object outside the list could change the result. Directly under `AddNot`, the adapters already tested the
  list correctly. Through a pull, the wrong answers told whether an object was related to objects that the
  pull leaves out or whose role the user may not read. In `Allors.Database.Data`, an `Equals` without a role
  type or an association type compares with the object whose id the argument of its `Parameter` holds. It
  compared with its `Object` instead, so when only its `Parameter` named an object, it matched no object on
  the Memory adapter and threw an `ArgumentNullException` on the SqlClient and Npgsql adapters
  (GHSA-x5g2-qgqw-f729).

### Security

- `System.Text.Json`, `Microsoft.Extensions.Identity.Core` and `Microsoft.AspNetCore.Identity.UI` move from 10.0.7
  to 10.0.16, and so do the Blazor packages `Microsoft.AspNetCore.Components.Web`,
  `Microsoft.AspNetCore.Components.Authorization`, `Microsoft.AspNetCore.Components.WebAssembly` and
  `Microsoft.AspNetCore.Components.WebAssembly.DevServer`. Servers running .NET 10 also need the .NET and ASP.NET
  Core runtimes at 10.0.16 or a later 10.0 patch. Rebuild and redeploy self-contained applications with the
  patched runtime.
  - Before the update, JSON validation could consume excessive CPU and caching JSON property names could exhaust
    memory. Both issues can occur before sign-in.
    [CVE-2026-128145](https://github.com/dotnet/announcements/issues/527),
    [CVE-2026-136570](https://github.com/dotnet/announcements/issues/537).
  - Identity fixes excessive CPU use during Unicode normalization. Core's password sign-in uses Identity to
    normalize the user name before checking the password. Identity also fixes excessive resource use during
    passkey attestation and assertion by a signed-in user in applications that enable passkeys.
    [CVE-2026-133289](https://github.com/dotnet/announcements/issues/550),
    [CVE-2026-136581](https://github.com/dotnet/announcements/issues/547).
  - With the Blazor packages, `Microsoft.Extensions.Validation` moves to 10.0.16, which fixes excessive CPU use when
    crafted input makes validation accumulate errors. It can occur before sign-in.
    [CVE-2026-136568](https://github.com/dotnet/announcements/issues/544).
- A pull by id or extent through the JSON API or the Local workspace adapter checks what the user may read. A
  procedure that returns a value derived from a role must check whether the user may read that role. Whether
  the user may read a role depends on the access control list of the object that holds it, the list that a
  sync uses as well: for a role, the object whose role the pull reads or follows, and for an association, each
  object at its other end. An extent answers only with the objects on which the user may read every role that
  its predicates, their paths and its sorts use, before it pages, and a nested extent or a predicate along an
  association counts only the objects on which the user may read the roles that it uses. A select, an include
  and a dependency follow a role or an association only where the user may read it, and a pull starts from,
  passes through and counts in its predicates no object of a class outside the workspace or that a mask hides.
  Before, which objects a pull returned, and in which order, answered questions about roles that the user may
  not read, also about roles in no workspace, such as a user's password hash, and a select, an include or a
  dependency could follow a relation that the user may not read. When predicates or sorts require read
  permission on the objects of an extent, the pull prefetches security for all the objects it finds. It checks
  their permissions as it reads them, so a bounded page can fill before it checks every object. A nested
  extent and an `Exists`, `InstanceOf` or `ContainedIn` along an association build lists of objects before the
  outer extent runs, and so do an `Exists` and an `InstanceOf` along a role whose type has a class outside the
  workspace or a mask, with every object that the role holds. An `Equals` or `Contains` along an association
  checks the named object directly (GHSA-x5g2-qgqw-f729).

## [3.1.7] - 2026-12-04

### Changed

- A checkpoint of a .NET workspace session reports the roles that a pull changed, on the Local and on the
  Remote adapters: a role that got another value in the database and, on the Local adapter, a role whose
  value became visible or hidden because the read access to it changed. Before, a checkpoint did not
  report such a change for an object without a pending edit.
- The part weighted-average cost is now maintained by a dedicated `PartWeightedAverageRule` that only
  recomputes when stock is received, instead of `PartQuantitiesRule` re-reading a part's entire
  inventory-transaction history on every inventory transaction. Consumption transactions (e.g. parts
  scanned on the shopfloor) no longer trigger the full-history recompute, which dramatically speeds up
  scanning of parts with long transaction histories. Behaviour is unchanged — the weighted average
  still updates identically on receipts — and the write is now guarded so an unchanged value no longer
  re-triggers downstream cost derivations.

### Added

- `WorkRequirement.WorkEffortPurpose` (enumeration Refurbishment / Maintenance / Repair): defaults to
  **Repair** on init, is copied onto the `WorkTask` created by `CreateWorkTask`, and is mirrored into
  `WorkRequirementVersion` for version history.
- Configuration is now delivered from outside the source tree via the **required** `ALLORS_CONFIG_ROOT`
  environment variable. Each server, command-line tool and integration test loads
  `$ALLORS_CONFIG_ROOT/<domain>/appsettings.json` (domain = `core`/`base`/`apps`) through the new
  `IConfigurationBuilder.AddAllorsConfiguration(domain, …)` helper, with environment variables layered
  last so they override the JSON. A missing variable or missing file fails fast with an actionable error
  instead of silently falling back to per-OS defaults.
- `InstallConfig` Nuke target copies a provider's templates into the config root, e.g.
  `./build.sh InstallConfig --provider npgsql --config-root /opt/allors`.
- Test databases are created on demand from an admin connection: `ALLORS_NPGSQL` / `ALLORS_SQLCLIENT`
  (matching the allors4 CI names) hold a connection allowed to create databases, and each test's connection
  string is derived from them by swapping the database name. The shared `DatabaseProvisioning` helper (over
  the provider-specific `Provisioning` types) drops/creates the database, and the in-process tests (the
  static adapter tests and the Core/Base `Server.Local.Tests`) self-provision a per-test-class database — so
  `dotnet test` runs against the containers with no pre-existing database and no SQL LocalDB. The legacy
  `ALLORS_TEST_SQLCLIENT_CONNECTION` / `ALLORS_TEST_NPGSQL_CONNECTION` names are still accepted as aliases;
  if neither is set the helper fails fast with an actionable error.
- `Commands Init` (Core/Base/Apps) drops and (re)creates the configured database from the admin connection,
  giving the out-of-process server tests and e2e flows a cross-platform provisioning step.
- `launchSettings.json` profiles for the Core/Base/Apps servers that select the database provider
  (e.g. *Core (Postgres)* / *Core (SqlClient)*) by setting `ALLORS_CONFIG_ROOT`.
- A `Merge.Tests` project for the resource `Merger` (`Core/Database/Merge`), driven black-box through its
  public `Input`/`Output` API. It covers structure preservation for overlapping keys (the regression that
  motivated the resx-merge fix — `<value>`/`<comment>` children and `xml:space`/`type` attributes survive),
  last-writer-wins precedence across input directories, key union, `<xsd:schema>`/`<resheader>` survival, and
  `Input` robustness (missing directories skipped, non-`.resx` files ignored, case-insensitive extension). The
  project is wired into the `DotnetCoreDatabaseTest` target (CI `CiDotnetCoreDatabaseTest`) so it actually gates.
- Comprehensive regression coverage for object versioning in `VersioningTests` (Base) — 16 tests over the
  `Order`/`OrderLine` model: changed vs unchanged unit / single-composite / many-composite roles;
  add / remove / clear / repopulate and order-independent set comparison on the many-role; version-snapshot
  history (each version keeps the value at its own derivation); sequential versions; several versioned roles
  changing in one cycle producing a single new version; independent child (`OrderLine`) versioning; and
  non-versioned roles not creating versions. Run by `CiDotnetBaseDatabaseTest`.

### Changed

- The database provider (SqlClient / Npgsql) is now selected by which template populates
  `ALLORS_CONFIG_ROOT` rather than by the host operating system. The in-repo `config/<provider>/<domain>`
  files are templates (with development defaults) copied to the config root (e.g. `/opt/allors`); real
  secrets belong in the deployed copy or in environment variables, not in source.
- Configuration file names are normalized to lowercase `appsettings.json` so the same files resolve on
  case-sensitive filesystems (Linux); previously the loader looked for `appSettings.json`.
- The SqlClient adapter's `LIKE` filter now follows ANSI semantics like the Npgsql and in-memory adapters:
  `%` and `_` are the only wildcards and `[` is matched literally. Previously T-SQL character classes
  (e.g. `[abc]`, `[a-z]`, `[^…]`) were active only on SqlClient, so the same `LIKE` pattern could match
  differently across adapters. Patterns that relied on SqlClient char-classes no longer match as classes
  (that behaviour was never portable to Npgsql/Memory).
- Database provisioning for the Nuke test/e2e targets now runs cross-platform via `Commands Init` against the
  Postgres/SQL Server containers instead of the Windows-only SQL LocalDB step; `--provider` selects both the
  admin connection and the derived `ConnectionStrings__DefaultConnection` passed to the child processes.
- The Npgsql legacy `AppContext` switches (`EnableLegacyTimestampBehavior`, `EnableStoredProcedureCompatMode`)
  are now set by a module initializer in the Npgsql adapter, so the server, command-line tools and tests get
  the same behaviour (previously only the adapter test fixture set them).
- The Core `Server.Local.Tests` / `Server.Remote.Tests` build their database through the adapter-aware
  `DatabaseBuilder` instead of a hardcoded SqlClient type, so they honour the configured provider.

### Removed

- The Windows-only `SqlLocalDB` build helper and the `MartinCostello.SqlLocalDb` build dependency; the build
  no longer provisions SQL LocalDB.
- Legacy per-project `appSettings.json` and `appSettings.{development,osx,windows}.json` files next to the
  servers, command-line tools and server tests. Configuration now comes solely from `ALLORS_CONFIG_ROOT`.

### Fixed

- The browser tests install their browser on Ubuntu 26.04. The e2e projects of Base and Apps Intranet
  referenced `Microsoft.Playwright` 1.59.0, which has no Chromium for that system (`Playwright does not support
  chromium on ubuntu26.04-x64`), so the two browser jobs of CI failed once the `ubuntu-latest` runner image
  became Ubuntu 26.04. The projects now reference 1.61.0, the first version that supports Ubuntu 26.04.
- `Session.Checkpoint()` of a .NET workspace session no longer throws an `InvalidCastException` after a
  pull merged a new version of an object that has a pending edit of a role that holds one object or
  several, on the Local and on the Remote adapters, which share the session.
- A push of the .NET Remote workspace adapter no longer removes a member of a collection from the database
  after another member of that collection received its database id in an earlier push of the session. The
  session keeps such a member at its place in the collection, and the push compared the ids of the
  collection out of order. On the Local adapter, setting the same members again then counted as a change.
- A reset object of a .NET workspace session no longer stays queued for the next push, so a change that
  another session makes to it no longer makes that push fail.
- The first pull after an object was created and pushed in a .NET workspace session reports the roles to
  which it brought another value, on the Local and on the Remote adapters.
- Pulls retry a transient `DbException` again, as syncs do. `PullController` ran under
  `InvokePolicy` instead of `PullPolicy`, so pulls stopped retrying when Invoke and Push were
  given a policy without retries.
- CI no longer fails intermittently with `Unable to process file command 'env' successfully. Invalid
  format '<version>'`. Under GitHub Actions, Nerdbank.GitVersioning's `SetCloudBuildVersionVars` MSBuild
  target appended its (unused) `Git*` version variables to the shared `$GITHUB_ENV` on every project
  build; because the Nuke build compiles projects in parallel, the concurrent appends interleaved and
  corrupted the file, failing a random matrix job. A new `dotnet/Directory.Build.targets` clears the
  `CloudBuildVersionVars` item before the target runs, skipping the emission. Assembly version stamping
  is unaffected, and `cloudBuild.setVersionVariables: false` does **not** gate this MSBuild-side write.
- Workspace objects are JSON-serializable again. `PrototypeObjectFactory` built each object's `toJSON` to call
  the non-existent `this.strategy.ToJSON()` (PascalCase), so `object.toJSON()` / `JSON.stringify(object)` threw
  `TypeError: this.strategy.ToJSON is not a function`. It now calls the real lowercase `this.strategy.toJSON()`
  (matching the sibling `toString`), so an object serializes to its `{ id }` projection instead of throwing.
- The workspace `nodeLeafs` pointer helper now returns the tree's leaf `Node`s instead of `undefined`.
  `resolveLeafs` is a standalone function, so `results.add(this)` added `this` (`undefined`, not a method
  receiver) for every leaf instead of the leaf `node`; `nodeLeafs` therefore returned a set containing
  `undefined`. It now adds `node`.
- The markdown field no longer leaks its EasyMDE/CodeMirror editor. The component created an EasyMDE editor
  (with a CodeMirror `change` listener) in `ngAfterViewInit` but never tore it down, so destroying the component
  left the editor and its listeners dangling (EasyMDE's `toTextArea` teardown never ran). It now overrides
  `ngOnDestroy` — `super.ngOnDestroy()` then `easyMDE.toTextArea()` — disposing the editor and restoring the
  original textarea.
- The localised-markdown field no longer leaks its EasyMDE/CodeMirror editor. The component created an EasyMDE
  editor (with a CodeMirror `change` listener) in `ngOnInit` but never tore it down, so destroying the component
  left the editor and its listeners dangling (EasyMDE's `toTextArea` teardown never ran). It now implements
  `ngOnDestroy` — `super.ngOnDestroy()` then `easyMDE.toTextArea()` — disposing the editor and restoring the
  original textarea.
- The filter-field dialog no longer saves a non-Between field as a Between range. `apply()` decided
  single-vs-Between solely from whether the `value2` control was truthy, but `value2` is never reset — so a
  value entered for a Between field leaked into a subsequently-selected non-Between field (whose `value2` input
  isn't shown, so the stale value survived) and the field was stored as a range (`FilterField.argument` →
  `[value, value2]`), producing the wrong predicate. `apply()` now takes the Between branch only when the field
  actually is Between (`this.isBetween && value2`).
- The Material single-file upload field can re-select a file after it was removed. `onFileInput` read the
  picked file but never reset the hidden `<input type="file">`, so its `value` kept the previous filename;
  after deleting the media, re-picking the **same** file did not fire the input's `change` event (a file input
  only re-fires when its value changes), so the file could not be re-selected. The input is now reset
  (`input.value = ''`) once the selection has been read.
- The Material prompt dialog's **Cancel** button no longer returns the typed value. Both the Ok and Cancel
  buttons in `dialog.component.html` bound `[mat-dialog-close]="value"`, so cancelling a prompt closed it with
  the same string as Ok; callers test the result for truthiness, so a cancelled prompt was indistinguishable
  from a confirmed one and the typed value was acted upon anyway. Cancel now closes with `undefined` (matching
  dismissal via Escape or a backdrop click), so a non-empty result unambiguously means the user pressed Ok.
- The dynamic **edit extent panel** no longer crashes when a displayed `DateTime` column is unset. Its row
  builder formatted every DateTime cell with `format(value, 'dd-MM-yyyy')` (date-fns), which throws
  `RangeError: Invalid time value` on a null value — so a single unset DateTime (e.g. an included organisation's
  `IncorporationDate`) threw while building the row array and the whole table failed to render. Both the display
  and include-display columns now guard the value (`value != null`) before formatting, matching the panel's
  existing period-date handling; an unset DateTime renders as an empty cell.
- The `Base` server and command-line tools loaded the `core` configuration instead of `base`, so the
  `config/<provider>/base` templates were never used. They now resolve the `base` domain.
- The `PersonEdit` Blazor page no longer crashes when its `{id}` route parameter is not a number. It parsed
  the segment with `long.Parse(id)` in `OnInitializedAsync`, throwing `FormatException` for a non-numeric id
  (e.g. `/person/edit/abc`); it now uses `long.TryParse` and skips the pull when the id is invalid (the page
  renders nothing instead of throwing).
- The Json API no longer auto-retries `Invoke` and `Push` on a `DbException`. Both are non-idempotent writes,
  but `PolicyService` retried them with the same policy as the idempotent `Pull`/`Sync` reads — so a
  `DbException` surfacing after the write's commit (e.g. an ambiguous / lost-ack commit, or post-commit work)
  made Polly re-run the controller delegate and re-apply the already-committed invocations/push (double
  execution). `Invoke`/`Push` now run once; `Pull`/`Sync` still auto-retry. Clients that need to retry a
  failed write must do so explicitly.
- The Json `Token` (login) endpoint now counts a failed attempt toward Identity lockout
  (`CheckPasswordSignInAsync(…, lockoutOnFailure: true)`); it previously passed `false`, so a wrong password
  never incremented the lockout counter and an account could be brute-forced indefinitely. With the default
  Identity options (5 attempts / 5-minute lockout) and the lockout-aware `AllorsUserStore`, repeated failures
  now lock the account. (Security.)
- The Blazor.Bootstrap.Site server's Identity logout page (`Areas/Identity/Pages/Account/LogOut.cshtml`) no
  longer carries `@attribute [IgnoreAntiforgeryToken]`, so the logout POST is antiforgery-protected again.
  Without it, a cross-site request could log a signed-in user out without consent (logout CSRF). The
  scaffolded logout form (`_LoginPartial`) already posts the antiforgery token, so normal logout is
  unaffected. (Security.)
- The production error handler no longer returns raw exception detail to clients. `ExceptionHandler`'s
  middleware wrote `error.Message` to the response in non-development environments (the full error is already
  logged server-side), leaking internal details (e.g. SQL errors, paths). Production responses are now a
  generic message (`"An internal server error has occurred."`, or `"Authentication token expired."` for an
  expired token); Development still returns the message and stack trace. (Security.)
- The image content endpoint's stale-revision redirect now targets `/allors/image/{id}/{revision}` instead of
  `/image/{id}/{revision}`. `BaseImageController.Get` is routed at `/allors/image/...`, but on a revision
  mismatch it issued a permanent redirect to a path missing the `/allors` prefix — which matches no route, so
  the redirect 404'd instead of serving the current revision. The prefix now matches the route (and the
  image URL builders, which already emit `/allors/image/...`).
- The Json API's `Pull` no longer crashes (`NullReferenceException` → HTTP 500) when a request dependency
  carries an unknown or wrong-kind meta tag. `Api.ToDependencies` cast each client-supplied tag
  (`FindByTag(...)`) to `IComposite`/`IRelationType` and dereferenced it unchecked, so a bogus `o`/`a`/`r`
  tag null-crashed the whole pull. Unresolvable dependencies — which are only prefetch hints — are now
  skipped (and logged as a warning, since they indicate a faulty client), so the pull proceeds normally.
- The workspace UML diagram template (`Workspace/Templates/uml.cs.stg`) now renders a many-valued role as
  an array type (`ElementType[]`), matching the database diagram template; its many-valued branch previously
  emitted the element type without the `[]`, so a collection role looked like a single-valued one.
- `Core/commands.sh` now forwards its arguments with `"$@"` instead of the unquoted `$*`, so an argument
  containing spaces (or shell glob characters) reaches `Database/Commands` as a single token instead of
  being word-split/globbed. Previously e.g. a file path with a space was split into several arguments.
- `Base/commands.sh` had the identical unquoted `$*` defect; it now also forwards its arguments with
  `"$@"`, so an argument containing spaces (or shell glob characters) reaches `Database/Commands` as a
  single token instead of being word-split/globbed.
- The resource `Merger` no longer corrupts a resx `<data>` entry when the same key appears in more than one
  input directory. For an existing key it ran `data.Value = mergeData.Value`, whose setter replaces the
  entry's child elements (the `<value>`, and any `<comment>`) with a single raw-text node — emitting
  `<data name="…">text</data>` instead of `<data name="…"><value>text</value></data>`, which is not valid
  resx. It now replaces the whole element with a clone of the incoming one (matching the new-key branch),
  preserving the `<value>`/`<comment>` children and the incoming attributes.
- `PrefetchPolicyBuilder.WithNodes` now nests a tree node's child prefetch rules under their parent role
  instead of flattening them onto the root policy. The `WithNode` helper created a nested builder for the
  child nodes but recursed on the outer builder (`@this`), so the nested policy was always empty (deeper
  tree levels were never prefetched) and the child rules — and their security rules — leaked onto the
  outer policy. It now recurses on the nested builder.
- Object versioning no longer creates a redundant `*Version` on every derive of a versioned object that has a
  non-empty many-role (and no longer throws when comparing one). `VersionedExtensions.CoreOnPostDerive`'s
  many-role change check led with `!(!versionedRole.Any() && !versionRole.Any())`, which is `true` whenever
  either side is non-empty — so the role always looked "changed" (a new version every derive) and the real
  `Count()`/`SequenceEqual` comparison was short-circuited. Removing that clause exposed a second defect: the
  comparison ordered the composites with `OrderBy(s => s)` on `IObject` (which is not `IComparable`), throwing
  `ArgumentException`. The clause is removed and the composites are ordered by `.Id`, so a versioned many-role
  now creates a new version only when its contents actually change.
- The remote workspace adapter's `IPullResult.GetValue<T>` now converts a pulled value to `T` instead of
  hard-casting the raw deserialized JSON. `PullResult.Values` exposes values as received over the wire (a
  `JsonElement` for System.Text.Json, a boxed/`JToken` value for Newtonsoft), so `GetValue<T>` threw
  `InvalidCastException` (e.g. casting `JsonElement` to `int`/`byte[]`). It now routes the value through the
  adapter's `IUnitConvert`, mapping the requested CLR type to its unit tag, so values round-trip to the correct
  type. (Pull values are sent untagged, so the conversion is keyed by `T`.)
- The image content endpoint no longer returns HTTP 500 for an overlay-only request (an overlay with no
  width). `BaseImageController.Get` enters its image-processing branch when a width *or* an overlay is
  supplied, but always passed `w.Value` to `Process`, throwing `InvalidOperationException` when only the
  overlay was set (width null). `Process` now takes a nullable width and resizes only when one is given; an
  overlay-only request keeps the original dimensions and just draws the overlay.
- The workspace adapters' session-origin `SetCompositeRoleMany2One` no longer leaves a stale inverse when an
  object's many-to-one composite role is reassigned. When changing `A`'s role from `PR` to `R` it detached the
  *new* role `R` (a no-op, since `A` was not yet associated with `R`) instead of the *previous* role `PR`, so
  `PR`'s inverse association still listed `A` while `A`'s role was already `R`. It now detaches the previous
  role, matching the one-to-one sibling. Affects the Local and Remote workspace adapters.
- The Blazor server workspace configuration now parses the Allors user id from the `NameIdentifier` claim as a
  `long` instead of an `int`. Object ids are `long` (`DefaultStructRanges<long>`, and
  `DatabaseConnection.UserId` is `long`), so `int.Parse` threw `OverflowException` once a user's id exceeded
  `int.MaxValue` (~2.1 billion), preventing the workspace from being created for that user.
- The workspace `ContainedIn` predicate with an explicit object list now round-trips over the JSON protocol.
  Both `ToJsonVisitor`s (the workspace and the database one) serialized the objects to the `vs` (values) field,
  but the database `FromJsonVisitor` reads them from `obs` (the object-id field), so the object list was lost in
  transit — a `ContainedIn { Objects = … }` pull reached the server with neither objects nor extent and failed
  with HTTP 500. The writers now use `obs`, matching the reader and the `ob`/`obs` convention. (The `Extent`
  form of `ContainedIn` was unaffected.)
- A required many-valued role is now flagged as missing when its collection is empty. `RoleField.Validate`
  tested `Model == null`, but for a many-valued role `Model` is a non-null (possibly empty) composites
  collection, so an empty required many-role was never reported as required. It now treats an empty collection
  as missing for many-valued roles; unit and single-composite roles keep the existing null check.
- The Local workspace adapter's `Push` now releases (disposes) the database transaction it opens, instead of
  leaving it open. `Session.PushAsync` previously returned without disposing on both the error path (the early
  return when the push has errors — the transaction was then neither committed nor rolled back) and the success
  path (committed but never disposed), leaking a database connection on every push — benign on the in-memory
  adapter but a real connection leak on the SQL adapters. The transaction is now released on every path via
  `try`/`finally`; on the error path disposal rolls back the uncommitted failed push.
- The Local workspace adapter's `Pull` now releases (disposes) the database transaction it opens, once the
  pull has been executed and synced, instead of leaving it open. Previously `Session.PullAsync` / `CallAsync`
  created a transaction per pull that was never committed or disposed, leaking a database connection on every
  pull — benign on the in-memory adapter (which reuses a single transaction) but a real connection leak on the
  SQL adapters. The transaction is now released on every path via `try`/`finally`.
- The Local workspace adapter's `Invoke` now releases (disposes) the database transaction it opens, once the
  method invocations have executed and been committed/rolled back, instead of leaving it open. `Session.InvokeAsync`
  previously created a transaction per invoke that was committed/rolled back but never disposed — the same
  connection leak as `Pull` above (benign on the in-memory adapter, a real connection leak on the SQL adapters).
  The transaction is now released on every path via `try`/`finally`.
- The SQL adapters' `CreateObjects` stored procedure now holds the generated object id in a `bigint` variable
  instead of `INT`/`integer`, so creating objects no longer overflows once ids pass `int.MaxValue` (≈2.1 billion):
  SqlClient's `@IDS` table variable and Npgsql's `ID` variable. (The unused `@O INT` declaration on SqlClient was
  also removed.)
- The SQL adapters' shared `Database` caches (`concreteClassesByObjectType`, `sortedUnitRolesByObjectType`) are
  now `ConcurrentDictionary`s populated via `GetOrAdd`, so concurrent transactions no longer race while lazily
  computing concrete classes / sorted unit roles — an unsynchronized `Dictionary` write could previously corrupt
  the cache or throw. The cached values are immutable once built.
- The SQL adapters' serialization `Load` now reads the staging objects table using the configured schema
  (`{SchemaName}._o`) instead of a hardcoded `allors._o`, so loading into a database configured with a
  non-default `SchemaName` no longer fails with "Invalid object name 'allors._o'". Fixes the SqlClient and
  Npgsql adapters.
- `Extent.CopyTo(array, index)` for a converted extent (the `IObject[] → Allors.Database.Extent` cast) now
  begins copying at the requested destination `index` instead of always at `0`. The override hardcoded `0` as
  the `Array.Copy` destination, ignoring its `index` parameter and overwriting earlier elements of the target.
- Prefetching (SQL adapters) now uses an object's modified (uncommitted) composites role.
  `PrefetchTryGetCompositesRole` set its out-parameter from the modified role but always returned `false`, so
  the prefetcher ignored it and prefetched the committed value instead — leaving targets added in the
  transaction out of the transitive prefetch (extra database round-trips).
- `Instantiate(IEnumerable<long>)` (SQL adapters) no longer throws `ArgumentException` ("An item with the
  same key has already been added") when the ids contain a duplicate of an already-cached object alongside
  an uncached id; the per-id reference lookup now tolerates duplicate keys.
- The SQL adapters no longer emit invalid SQL for a `NOT (association ContainedIn enumerable)` filter on a
  many-to-many association (or a relation without exclusive database classes): that branch opened three
  parentheses but closed only two, causing a syntax error (`Incorrect syntax near ')'`) at query execution.
- The in-memory adapter's change set now reports the association that is displaced when a one-to-one
  composite role is reassigned. `SetCompositeRoleOne2One` recorded the displaced association's original
  role as the wrong value, so when the new association had no prior role its role change (now → null) was
  trimmed out and omitted from the change set.
- The in-memory adapter's `LIKE` filter now follows SQL `LIKE` semantics: `%` (any sequence) and `_`
  (any single character) are wildcards and every other character — including regex metacharacters such
  as `.`, `(`, `[`, `\` — is matched literally. Previously the pattern was compiled to a regex without
  escaping, so metacharacters were misinterpreted and `_` was treated literally.
- `DefaultStructRanges.Union` no longer drops a leading element equal to `default(T)` (e.g. `0`).
  Both merge branches relied on a sentinel that never fired (`Equals(previous, default)` resolves
  `default` to `null`, so it is always false for a value type); they now use a nullable `T? previous`
  sentinel (`previous == null`), matching the `DefaultClassRanges` sibling. Object-id ranges never contain `0`
  (`0` denotes null), so this is a generic data-structure correctness/consistency fix.
- `BarcodeTest.Default` now asserts the generated barcode image instead of only writing it to disk. The test
  produced a barcode via `IBarcodeGenerator` and wrote the bytes to `barcode.png` without any assertion, so it
  passed even if `Generate` returned `null`/empty/non-image data (the generator returns `null` when PNG
  encoding fails). It now asserts the result is non-null, non-empty, and begins with the PNG file signature.
- E2E tests no longer fail on transient browser network errors (`net::ERR_NO_BUFFER_SPACE` and
  similar socket/connection errors) that surface sporadically on CI. The console-error assertion
  now ignores this known-transient class while still catching real JS errors and HTTP 4xx/5xx
  resource failures.
- `MediaTest.ModifyMediaContent` now re-derives after changing the media content and asserts the outcome,
  instead of asserting the pre-modification state. It set `MediaContent.Data` to an empty array but never
  called `Derive()` again, so its assertions still reflected the original (valid) derivation and the test
  passed even though emptying the data should be rejected. It now re-derives and asserts the derivation
  reports an error (`MediaContent`'s post-derivation rejects empty data), matching `BuilderWithEmptyData`.
- SqlClient adapter tests now run with a 300s command timeout and `Connection Timeout=0` against
  SQL Server LocalDB, matching the Npgsql adapter tests. This stops sporadic CI failures
  (`SqlException: Execution Timeout Expired`) caused by LocalDB slowness on hosted runners.
- CI now runs on `ubuntu-latest` with PostgreSQL and SQL Server provided as **service containers** (the
  Windows-only SqlLocalDB install and the host PostgreSQL service/bootstrap steps are gone). The
  database/server/workspace/e2e suites run on **SqlClient**, each adapter has its own adapter test
  (Memory/SqlClient/Npgsql), and admin connections come from `ALLORS_NPGSQL` / `ALLORS_SQLCLIENT` with
  `Commands Init` provisioning the databases. Previously the database/workspace/e2e targets defaulted to
  the `sqlclient` build provider on a runner with no SQL Server, and aborted on the (fail-fast) missing
  admin connection. Running the full database/server/workspace/e2e suite on **Npgsql** is a tracked
  follow-up — it surfaces pre-existing npgsql-specific issues (result ordering, long index-name truncation,
  an `Equals` empty-pull).
- The Npgsql adapter now connects to the lower-cased database name, matching the database that
  `Provisioning`/`Commands Init` actually creates (PostgreSQL folds unquoted identifiers to lower-case).
  A configured non-lower-case `Database=` (e.g. a deployed `Database=AllorsCore`) previously created
  `allorscore` but left the server trying to connect to `AllorsCore`. `Provisioning.DatabaseName` is
  lower-cased for the same reason.
- Re-initializing a database (`Init`, as the server does on every `Test/Setup`) now resets the
  data-scoped database services (the identity/security/permission caches) in `DatabaseServices.OnInit`.
  `Init` recreates the schema and restarts object-id allocation, but the stale UniqueId→object-id
  mappings were kept, so a repeated `Setup` on Npgsql failed with
  `DerivationException: Grant.Subjects, Grant.SubjectGroups at least one!` — the security `Setup` merger
  resolved a Grant to a wiped id and never re-linked its subjects. Guarded by a new `RepeatedSetupTests`
  (runs under `CiDotnetCoreDatabaseTest` on every adapter). Unblocks the out-of-process Npgsql server
  tests previously noted under "Known limitations".
- The Angular e2e test harness (`Base`, `AppsIntranet`) now builds its database through the adapter-aware
  `DatabaseBuilder` and loads configuration via `ALLORS_CONFIG_ROOT` (`AddAllorsConfiguration`), instead
  of a hardcoded `SqlClient` adapter and local `appSettings.{platform}.json`. The e2e suites therefore run
  on whichever provider the build selects, not only SQL Server.
- The Server/Configuration projects now reference `SkiaSharp.NativeAssets.Linux` (and pin `SkiaSharp` to
  the Servers' `3.119.2`), so the ZXing/SkiaSharp barcode generation ships `libSkiaSharp.so` for Linux.
  Previously the native library was absent on Linux, crashing the Base/Apps domain tests, `Commands
  Populate` and the Server with `libSkiaSharp.so: cannot open shared object file`.
- The CI `Upload TRX artifacts` step (test-result diagnostics) now runs only on failure and is
  non-gating (`continue-on-error`), so a transient GitHub artifact-service flake on the success path
  no longer fails the whole job. The test report is still published on every run — the reporter reads
  the `.trx` from disk, not from the uploaded artifact.
- `IImageService.Source`'s `background` parameter now defaults to `"FFF"` on the interface, matching the
  `LocalImageService` / `WeservImageService` implementations (which already defaulted to `"FFF"`). C# binds
  optional-argument defaults from the static type of the receiver, and the service is consumed through the
  `IImageService` interface (DI-registered, injected into `Image.razor`), so callers that omitted `background`
  picked up the interface's `null` default — not the impls' `"FFF"` — and PNG image URLs were built with an
  empty `b=` / `bg=` (background) query parameter. The interface and both implementations now agree.

### Security

- A session of the Local workspace adapter applies the revocations of an object. It ignored them: a role
  that a revocation denies stayed readable, with its value, and writable, and a method that it denies
  stayed executable, because the record of an object held the ids of its revocations where the permission
  check expects the ids of the permissions that they deny. A Local record is now rebuilt when the grants
  or the revocations of its object change, also when an existing revocation is edited, and it holds only
  the roles that the user may read. Adding members to a collection that the user may write but not read
  keeps the members that the database holds. On the Local and on the Remote adapters, a pull checks for a
  merge conflict only when the version of the record changed, so a change of permissions alone no longer
  reports a merge error.
- A session of the Local workspace adapter keeps its pending edits when the read access to their roles
  changes. A change of permissions alone leaves an edit in place. When the version of the object changes
  while an edited role is hidden, the pull reports a merge conflict and the session keeps the version it
  had, so that a pending write cannot overwrite a change that the user did not see. Additions to and
  removals from a collection survive a change of read access, and a push keeps the members that the
  database holds. A role with one object that the user may write but not read can be cleared, a member can
  be removed from a collection that the user may write but not read, and a reset discards a pending edit of
  a role that the user cannot read. On the Local and on the Remote adapters, a pending addition to or
  removal from a collection survives a pull that changes which of its members are visible.

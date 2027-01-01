---
title: "The workspace"
description: "How a client works with the objects of the database through a workspace: connections, workspaces and sessions, the Local and Remote adapters, what a pull brings into a session, what the user may read and write there, and what a push stores."
audience: "Users"
kind: "Explanation"
status: "Current"
---

> **Status: Current.** [Where this is implemented](#where-this-is-implemented) names the code and
> the tests.

A workspace is how code outside the database works with its objects: a user interface, a client
of a server, a test. It works for one user. It brings the objects that the user's pulls find into
a session, keeps the user's changes there, and sends them to the database, which checks them,
derives and commits. Code in the database works in a transaction instead, as
[Objects and relations](objects-and-relations.md) describes.

This page explains the .NET workspace. [Use a workspace](use-a-workspace.md) gives the steps,
[Pulls](pulls.md) lists what a pull can ask for, and
[The TypeScript workspace](typescript-workspace.md) describes the TypeScript libraries. The
examples use the [sample application](create-an-application.md), in which a worker may read
work items, mark them done and read the names of people.

## Connection, workspace and session

```mermaid
flowchart TD
    accTitle: The parts of a workspace
    accDescr: The application creates a database connection, which acts for one user. The connection creates a workspace, and the workspace creates sessions. The connection of the Local adapter calls the database in the same process. The connection of the Remote adapter calls the JSON API of a server, which calls the database.
    C["DatabaseConnection, for one user"] -- "CreateWorkspace()" --> W["IWorkspace"]
    W -- "CreateSession()" --> S["ISession"]
    C -- "Local" --> D[("Database")]
    C -- "Remote" --> A["JSON API of a server"]
    A --> D
```

An arrow points from a part to what it creates or calls. A workspace creates as many sessions as
the application needs. The connection of the Local adapter calls the database in the same process,
and the connection of the Remote adapter calls the JSON API of a server over HTTP.

| Part | What it holds |
| --- | --- |
| `DatabaseConnection` | The configuration of the workspace, the user, and the records of the objects that its sessions have pulled. A workspace adapter provides the class. |
| `IWorkspace` | The configuration and the services of the workspace, such as the metadata, `workspace.Services.Get<M>()`. |
| `ISession` | Objects and their changes, and the methods that pull, push and invoke. |

- **The configuration** names the workspace, gives its metadata and the factory of its typed
  objects, and lists the rules of its sessions. [`[Workspace]`](model.md#attributes) decides which
  classes, roles and methods a workspace of a name has, and the generator writes the metadata and
  the typed classes of one, `Default` in the sample. Give the configuration the name of that
  workspace. The Local adapter works with the database as that workspace; for the Remote adapter
  the server decides the workspace of each request, as [The workspace](json-api.md#the-workspace)
  of the JSON API describes.
- **A connection acts for one user:** for the Local adapter the user whose id the application
  gives it, for the Remote adapter the user who signed in. Create a connection for each user, and
  give each connection of the Remote adapter an `HttpClient` of its own: the sign-in puts the token
  on the `HttpClient`, so connections that share one act for the user who signed in last.
- **A session is a unit of work,** such as a screen. Each session has objects of its own: two
  sessions that pull the same object each hold an object for it, and putting an object of one
  session in a role of an object of another throws an `ArgumentException`. The records belong
  to the connection, and its sessions share them.

## The adapters

| Adapter | Project | Where it runs | The user |
| --- | --- | --- | --- |
| Local | `Allors.Workspace.Adapters.Local`, for .NET 10 | In the process of the database. Each pull, push and invoke runs in a transaction of its own. | The id in `UserId`; there is no sign-in. |
| Remote, with System.Text.Json | `Allors.Workspace.Adapters.Remote.SystemText`, for .NET Standard 2.0 | Anywhere: it calls [the JSON API](json-api.md) of a server. | The user who signed in with `Login`; the bearer token goes with every request. |
| Remote, with Newtonsoft.Json | `Allors.Workspace.Adapters.Remote.Newtonsoft`, for .NET Framework 4.8 | As the System.Text.Json variant. | As the System.Text.Json variant. |

Both adapters offer the same interfaces. [Where the adapters differ](pulls.md#where-the-adapters-differ)
lists the pulls that give different results.

## What a pull brings into a session

A pull names objects of the database. The adapter brings their records into the connection, each
with the version of its object, its roles and what the user may do with it, and the session gets
an object for each:

- **Only the objects that a pull named are in the session.** `session.Instantiate<T>(id)` finds an
  object that a pull brought into this session, or one that the session created, and returns
  `null` for any other.
- **A role names its objects by id.** Reading a role that holds an object that is not in the session
  throws an `Exception` with the message `Strategy is not in Session.` A pull brings the objects
  that you read through a role when it includes them; [Pulls](pulls.md#include) shows how.
- **An association comes from the objects in the session.** `jane.WorkItemsWhereAssignee` holds the
  `WorkItem` objects of the session whose `Assignee` is Jane and whose role `Assignee` the user
  may read. Pull the objects at the other end first.
- **A record changes only with a pull.** The session does not see what others change in the
  database until it pulls the object again.

## What the user may read and write

The generated classes have `CanRead…` and `CanWrite…` properties for roles with
`Origin.Database`, and `CanExecute…` for methods with that origin. The session answers from the
object's state and its last pulled record. Code that holds an object through a generated interface
can check a role with `Strategy.CanRead(roleType)` or `Strategy.CanWrite(roleType)`.
[Security](security.md) explains how the database decides.

- **An unreadable role reads as empty from the record** (`null`, or no objects). The typed
  property of a required unit role of a value type, such as `Done` of `WorkItem`, a `bool`, is not
  nullable, so reading it then throws a `NullReferenceException`. Ask `CanRead…` first, as
  `CanReadDone`. The property throws as well on a new object whose role has no value yet. A
  required `String` or `Binary` reads as `null`. When a derived database role has an active
  [workspace rule](#rules-in-a-session), the getter returns the value of the rule before checking
  permission to read the record. Check `CanRead…` before displaying that value.
- **Writing a role does nothing when `CanWrite…` is false for it.** The setter throws nothing, the
  role keeps its value and the session records no change. Ask `CanWrite…` first.
- **A role that the user may write but not read** reads as empty. On the Local adapter,
  `Remove…` on such a role that holds one object still clears it: the next push removes the
  object from the role in the database.
- **A new object** has every role readable and writable in the session until it is pushed. The
  database decides at the push, as [Creating objects](security.md#creating-objects) explains.
- **The database checks again.** A push writes a role, and an invoke runs a method, only when the
  user may. What the session answers comes from the record and serves the user interface.
- **A role with `Origin.Session`** exists only in the session. The user may always read and write
  it, and a push does not send it.

## Changes and the push

Only edits to roles with `Origin.Database` set `session.HasChanges`. A session with edits only
to roles with `Origin.Session` therefore reports `false`. `session.Create<WorkItem>()` gives
the new object a negative id. Creating an object alone leaves `HasChanges` false, but the next
push still sends the object.

In a one-to-many role an object is in the collection of one object at most. Adding it to the
collection of another object, or assigning it there, takes it out of the collection that held it,
which is a change of the object that held it as well. The session reads that collection to do so.
When that collection holds an object that is not in the session, the move throws the `Exception`
with the message `Strategy is not in Session.` and changes nothing. Pull the objects of that
collection first.

`session.Checkpoint()` returns the change set since the previous checkpoint, or since the session
began. For each role type, its `AssociationsByRoleType` holds the objects on which that role
changed. A role changes through an edit in the session and through a pull that brings another
value: another version of the object, the first record of an object that the session created and
pushed, or, on the Local adapter, a role that the user may now read or may no longer read. An edit
of a role that the user may not read shows nothing in the session, so the change set leaves it
out. The session raises its `OnChange` event at each edit. For a pull it raises the event once
for each object that the pull changes in one of these ways and once for each object that the pull
adds to the session. It does so after it has applied the whole pull, so a handler can read every
object of that pull and take a checkpoint.

`object.Strategy.Reset()` discards all edits to database roles on one object. `session.Reset()`
does the same for every object with such an edit: the changed objects of the database that wait
for the next push and the objects that the session created, whether or not a
`session.Checkpoint()` came after the edit. Both forms of reset preserve the values of session
roles. New objects stay in the session and the next push still sends them. A changed object of
the database leaves the next push when it is reset: the push sends nothing for it, and a change
that another transaction made to it gives no version error.

`object.Strategy.RestoreRole(roleType)` discards the edit to one database role. When that was the
only edit of the object, it resets the object: `HasChanges` is false for it, and an object of the
database leaves the next push.

An object that was pushed and not yet pulled shows the pushed values until the next pull, and
those values are no pending edits. Both forms of reset and `RestoreRole` leave them as they are.
Such an object has a pending edit only when the application edited it while the Remote adapter
awaited the response of the push, as the list below describes. A reset or `RestoreRole` then
discards that edit and shows the pushed value.

A reset raises no `OnChange`, and the next `session.Checkpoint()` leaves out the roles that the
reset restored, also when an earlier checkpoint reported their edits. An application that shows
such a role reads it again after the reset. A reset takes no checkpoint: what the session
collected for the next change set before the reset, such as an object that it created or a role
that a pull changed, is still in that change set.

`session.PushAsync()` sends the new objects and the changed database roles. The database checks
versions and access, derives, and commits when nothing failed, as [Push](json-api.md#push)
describes for the server. The Local adapter takes similar steps in the process. The result reports
what failed in `VersionErrors`, `AccessErrors`, `MissingErrors`, `DerivationErrors` and
`ErrorMessage`, and `HasErrors` is true when one of them holds something.

- **A push that reports errors stores nothing,** and the session keeps its changes. See
  [Handle the errors of a push](use-a-workspace.md#8-handle-the-errors-of-a-push) for how to
  recover.
- **A push that succeeds gives each new object its id** in the database, and the object keeps it.
- **After a push the session waits for a pull.** The objects show the values that were pushed,
  and those values are no longer edits: `HasChanges` is false, `object.Strategy.Diff()` is empty,
  and `HasChanged` and `RestoreRole` of the strategy leave the pushed roles as they are. On each
  pushed object, `CanWrite…` is false for roles with `Origin.Database`, so a write does nothing.
  Pull those objects after every push to get their new versions and any values that the database
  derived.
- **An edit during a push stays a pending edit.** The Remote adapter awaits the response of the
  database, and the application can edit the session meanwhile. The Local adapter pushes without
  a wait. The push stores what the session held when it built the request. An edit made after
  that stays pending on top of the pushed value: `HasChanges` stays true,
  `object.Strategy.Diff()` gives the pushed value as the original, and a reset or `RestoreRole`
  shows the pushed value. An object created meanwhile waits for the next push. Pull first: until
  the pull a pushed object has its version from before the push, so a push that sends its later
  edit reports the object in `VersionErrors` and stores nothing.
- **A derivation error** has its message and the roles that it concerns, each with an object and a
  relation type. The object is `null` when the session does not hold it, as for a new object: the
  database gave the new object an id for the derivation and discarded it with the failed push.

## Versions and merges

Each record holds the version of its object, which changes when a transaction commits a change to
the object. A push sends the version of the record:

- **A version error.** When another transaction changed the object after the pull, the push
  reports the object in `VersionErrors` and stores nothing.
- **A merge.** A pull brings the new record. When the session changed a role that the new version
  changed as well, the pull reports the object in `MergeErrors`, `HasErrors` is true, and the
  session keeps its change and the earlier record. On the Local adapter that record takes the
  current permissions, and a role that the user may no longer read reads as empty. The Local
  adapter also reports the object when the session changed a role that the user may not read: a
  record leaves such a role out, so the session cannot tell whether the new version changed it.
  Otherwise the session keeps its changes on top of the new record, and the next push stores them.
- **No merge after a push.** The pull that follows a push takes the record of each pushed object
  as it is. An edit made while the Remote adapter awaited the response of that push stays on top
  of the record without a comparison. When another transaction changed the same role between the
  push and the pull, the pull reports no merge error and the next push replaces that change.
  Issue [#609](https://github.com/allors/allors3/issues/609) records this.
- **To take the database's value,** call `Reset()` on the `Strategy` of each object in
  `MergeErrors` and pull again.

## Methods

A database method that `[Workspace]` makes available gives the typed class a property that returns a
`Method`, such as `person.Delete`, and a property `CanExecute…`, such as `CanExecuteDelete`.
`session.InvokeAsync(person.Delete)` runs the method in the database for the user. The database
checks the version and the permission, runs the method, derives, and commits when nothing failed.
With `Isolated` in `InvokeOptions`, each method runs in a transaction of its own, and then
`ContinueOnError` goes on after one that fails, as [Invoke](json-api.md#invoke) describes. Pull
afterwards to see what the method changed.

## Rules in a session

A derived role can have a rule in the workspace: a class that implements `IRule` of the workspace,
usually through the base class `Rule` of Core's workspace domain. The rule names the class and the
role, and computes the value in `Derive`. The configuration lists the rules, and
`session.Activate(workspace.Configuration.Rules)` turns them on in a session; a rule counts only
as the instance that the configuration holds. Reading the role then calls `Derive`. Core's
test domain has `PersonSessionFullNameRule`, which derives `SessionFullName`, a role with
`Origin.Session`. The sample has no rule in its workspace.

## Where this is implemented

- `dotnet/System/Workspace/Allors.Workspace.Domain` holds `IWorkspace`, `ISession`, `IObject`,
  `IStrategy`, the results in `Api`, and the pulls in `Data`.
- `dotnet/System/Workspace/Adapters/Allors.Workspace.Adapters` holds what the adapters share. Its
  `Strategy`, in `Session`, answers `CanRead`, `CanWrite` and `CanExecute`, reads the roles and
  leaves out a write without permission. `Session/OriginState` holds the records of an
  object, its changes and the merge. The Local adapter, the Remote adapter and its two variants
  are in the folders next to it.
- The templates of the workspace are in `dotnet/Core/Workspace/Templates`; `domain.cs.stg` writes
  the typed classes, with their `CanRead…`, `CanWrite…` and `CanExecute…` properties.
- `dotnet/Core/Workspace/Tests` holds tests that `Tests.Local`, `Tests.Remote.Json.SystemText` and
  `Tests.Remote.Json.Newtonsoft` run on each adapter against Core's test domain, among them
  `SecurityTests`, `PushTests` (`PushShouldUpdateId`), `MergeTests`, `MethodTests` and
  `DerivationTests`. `ManyToManyTests.SetRoleOld` checks that `CanWrite…` is false after the push
  of a new object, and that a write then does nothing. `WorkspaceResetTests.ResetOne2OneWithoutPush`
  checks that reading a role after a reset throws when its object was never pulled.
  `PushTests.PushAfterReset`, `PushTests.PushAfterSessionReset` and
  `PushTests.PushAfterResetInChangeHandler` check that a reset object leaves the next push, and
  `PushTests.PushAfterRestoreOfTheOnlyEdit` that an object does so after `RestoreRole` of its only
  edit. `PushTests.EditsDuringPush`, in the two Remote test projects, holds the request of a push
  and checks that an edit made meanwhile stays pending and that the push after the pull stores it.
  `PushTests.SessionResetDiscardsAnEditFromBeforeACheckpoint`,
  `PushTests.SessionResetDiscardsTheSameEditTwice` and
  `PushTests.SessionResetDiscardsTheEditsOfANewObject` check that a session reset discards every
  edit, and `PushTests.SessionResetPreservesAPushedObject` and
  `PushTests.SessionResetPreservesAPushedObjectReferencedByAPull` that it leaves a pushed object
  as it is. `PushTests.PushLeavesNoPendingEdit` checks that a push leaves no pending edit,
  `PushTests.ResetPreservesAPushedObject` and `WorkspaceResetTests.ResetUnitAfterPushTest` that a
  reset of one pushed object leaves it as it is, and
  `ChangeSetTests.ChangeSetAfterResetOfAPushedObject` that the checkpoints after such a reset and
  after the pull report nothing. `ChangeSetTests.ChangeSetAfterPullOfNewVersion` checks that a
  checkpoint reports a role that a pull changed and that the session raises `OnChange` for its
  object,
  `ChangeSetTests.ChangeHandlerCanReadAndCheckpointAnIncludedObject` that a handler of that event
  can read an included object and take a checkpoint, and
  `ChangeSetTests.ChangeSetAfterStrategyResetAndPullOfNewVersion` that a checkpoint after a reset
  of one object reports only what a later pull changed.
  `ChangeSetTests.ChangeSetAfterResetOfACheckpointedEdit` checks that a reset raises no event and
  that the next checkpoint leaves out the restored role, and
  `ChangeSetTests.ChangeSetAfterSessionResetReportsWhatCameBeforeTheReset` that a session reset
  leaves the pending change set as it is. On the Local adapter,
  `ChangeSetTests.ChangeSetAfterReadAccessChanges` checks that a checkpoint reports a role that
  the user may no longer read or may read again,
  `ChangeSetTests.ChangeSetLeavesOutAnEditOfAnUnreadableRole` that it leaves out an edit of a role
  that the user may not read, `ManyToOneTests.RemoveUnreadableRole` that such a role can be
  cleared, and `SecurityTests.ChangedRevocation` that a new version conflicts with an edit of
  such a role.
  `OneToManyTests.MovingAMemberLeavesTheOtherMembersOfItsCollection` checks that a move in a
  one-to-many role takes just the moved object out of the collection that held it, and
  `OneToManyTests.AddingAMemberWithAnUnpulledSiblingLeavesBothCollectionsIntact` that the move
  throws when that collection holds an object that was never pulled.
  `WorkItemTests`, in `sample/Workspace/Tests`, runs the sample's workspace on both adapters.
  No test reads an unreadable required role or writes a role that the grants of the user do not
  allow.

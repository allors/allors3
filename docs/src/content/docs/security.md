---
title: "Security"
description: "How Core decides what a user may do with an object: users, user groups, permissions, grants, security tokens and revocations, what Core's setup creates, and where the platform checks access."
audience: "Users"
kind: "Explanation"
status: "Current"
---

> **Status: Current.** [Where this is implemented](#where-this-is-implemented) names the code and
> the tests.

Core decides what a user may do with an object: read one of its roles, write one, or execute one
of its methods. The decision follows from objects in the database, of classes that Core declares,
so an application controls access by creating such objects and relating them.
[Grant access](grant-access.md) gives the steps. This page explains the model behind them, what
Core's setup creates and where the platform checks access.

## The objects that decide access

```mermaid
flowchart TD
    accTitle: The objects that decide access
    accDescr: An object refers to security tokens in its role SecurityTokens and to revocations in its role Revocations. A security token holds grants in its role Grants. A grant holds one Role in its role Role, users in its role Subjects and user groups in its role SubjectGroups. A user group holds users in its role Members. A Role holds permissions in its role Permissions, and a revocation holds the permissions that it denies in its role DeniedPermissions.
    O["Object"] -- SecurityTokens --> T["SecurityToken"]
    O -- Revocations --> V["Revocation"]
    T -- Grants --> G["Grant"]
    G -- Role --> R["Role"]
    G -- Subjects --> U["User"]
    G -- SubjectGroups --> UG["UserGroup"]
    UG -- Members --> U
    R -- Permissions --> P["Permission"]
    V -- DeniedPermissions --> P
```

Each arrow is a relation of Core's model. It points from the object that holds the role to the
objects in that role, and its label is the name of the role: a `Grant` holds one `Role` in its
role `Role`. An arrow shows the role, the forward end of the relation; the
[association](terminology.md#relations) leads back.

| Type | What its objects are |
| --- | --- |
| `User` | An interface for someone who [signs in](authentication.md). An application declares a class that implements it; in the sample application that is `Person`. |
| `UserGroup` | A named group of users, in its role `Members`. |
| `Permission` | The permission for one operation on the objects of one class. Each class has one `CreatePermission`. For that class, each role with `Origin.Database` has a `ReadPermission` and a `WritePermission`, and each method has an `ExecutePermission`. |
| `Role` | A named set of permissions, in its role `Permissions`. |
| `Grant` | Gives the permissions of its `Role` to the users in its role `Subjects` and to the members of the user groups in its role `SubjectGroups`. |
| `SecurityToken` | A set of grants, in its role `Grants`, for the objects that refer to it. |
| `Revocation` | A set of permissions, in its role `DeniedPermissions`, that it denies to every user. |

Core declares the roles `SecurityTokens` and `Revocations` on its interface `Object`, so every
class that implements `Object`, directly or through another interface, has them. `Revocations`
is a [derived role](derivations.md). Core derives nothing into it: the application gives an object
its revocations, normally in a rule.

## How access is decided

For one user and one object, Core builds an access control list, an `IAccessControlList`:

1. **The security tokens.** These are the security tokens in the object's role `SecurityTokens`,
   with those of the object that it delegates its access to, if any. An object without any uses
   the default `SecurityToken` of the database. While the object is new in its transaction, it
   uses the initial `SecurityToken` instead.
2. **The grants.** These are the grants of those security tokens that count the user among their
   effective users: the user is one of their `Subjects`, or a member of one of their
   `SubjectGroups`.
3. **The revocations.** These are the revocations in the object's role `Revocations`, with those
   of the object that it delegates its access to, if any.
4. **The decision.** The user has a permission when one of the grants gives it, through its
   `Role`, and none of the revocations denies it.

The list answers `CanRead` and `CanWrite` for a role type of the object's class, and `CanExecute`
for a method type. `CanWrite` is false for a derived role, whatever the grants give.

Several consequences follow from these steps:

- **Security tokens of its own replace the defaults.** An object whose role `SecurityTokens` holds
  a security token does not use the default `SecurityToken`, nor does an object whose delegate
  has one. Add the default one as well when its grants should keep applying.
- **A new object without security tokens of its own uses the initial security token.** Until the
  transaction that created the object commits, the grants of the initial `SecurityToken` decide;
  afterwards those of the default one. Code that asks for the access control list of such an
  object in the transaction that created it gets the answer for a new object.
- **A grant applies through a security token.** A `Grant` that no security token holds gives
  nothing.
- **A revocation applies to every user,** the members of Administrators included.
- **Changes count once they are committed.** The security service of the database, `ISecurity`,
  caches grants, security tokens and revocations by the version of their objects, and a version
  changes when a transaction commits. A change to a grant, a user group or a security token that
  is not committed yet can go unseen. An access control list also keeps what it found for each
  object: build a new one after a change.
- **Three rules keep access up to date.** `GrantEffectiveUsersRule` derives the effective users of
  a `Grant` from its `Subjects` and the `Members` of its `SubjectGroups`.
  `GrantEffectivePermissionsRule` takes the permissions of its `Role`.
  `SecurityTokenSecurityStampRule` gives a security token a new `SecurityStamp` when one of its
  grants changes, so that the security service reads the security token again. An application
  lists the three among its rules, with Core's other rules;
  [Write a rule](write-a-rule.md#3-register-the-rule) says why a rule that is not listed never
  runs.
- **Delegated access.** An object of a class that implements `DelegatedAccessObject` uses the
  security tokens of the object in its role `DelegatedAccess` together with its own, and falls
  back to the default or the initial security token only when neither has any. It also takes the
  revocations of that object.

## Permissions

The `Permission` objects are data in the database. Core's service `IPermissions` creates them:
its method `Sync` creates the permissions that the model calls for and deletes those whose class,
relation type or method type the model no longer has.

A role with `Origin.Session` exists only in a workspace session. The session reads and writes
it without consulting a database permission.

Core's setup does not call `Sync`. After Core's setup a database therefore has no permissions,
and the security service of the database, `ISecurity`, cannot be created: asking for it throws
`KeyNotFoundException`. Issue [#419](https://github.com/allors/allors3/issues/419) records this.
An application calls `Sync` in its own setup;
[Grant access](grant-access.md#1-create-the-permissions) shows where.

A `Role` gets its permissions from the security setup, `Security.Apply()`, which the setup runs
when `Config.SetupSecurity` is true. Core's part of the hook `OnPreSetup` clears `Permissions`
and `Revocations` on every `Role` object. The methods `Grant` of `Security` can give permissions
again in the parts of the other domains in `OnPreSetup`, in `CoreSecure` or `CustomSecure` of an
objects class, or in the hook `OnPostSetup`. If the application uses revocations to restrict
access to a `Role` object itself, it must also put them back after Core's hook.

The sample's upgrade runs this security setup on the loaded population, so an upgrade resets the
permissions of every `Role`. Permissions that a `Role` got in any other way, such as from a user
at run time, are gone afterwards, and a `Role` that a user created at run time has none, because
no code grants it any.

## What Core's setup creates

[Populations](populations.md#a-new-population) explains the setup. With `Config.SetupSecurity`
true, which is the default, Core's setup creates five `Role` objects: Administrator, Creator,
Guest, GuestCreator and Owner. It also creates three `UserGroup` objects without members:
Administrators, Creators and Guests. Core gives the `Role` objects no permissions; an application
grants each one what it allows.

The setup creates four grants and three security tokens. The objects classes `Grants` and
`SecurityTokens` name them:

| `Grant` | Its `Role` | Its `UserGroup` | On the security tokens |
| --- | --- | --- | --- |
| `Grants.Administrator` | Administrator | Administrators | initial, default and administrator |
| `Grants.Creators` | Creator | Creators | initial |
| `Grants.GuestCreator` | GuestCreator | Guests | initial |
| `Grants.Guest` | Guest | Guests | default |

`SecurityTokens.InitialSecurityToken` and `SecurityTokens.DefaultSecurityToken` are the initial and
the default security token; `SecurityTokens.AdministratorSecurityToken` holds only the grant of
the administrators.

With `Config.SetupSecurity` false, the setup creates the `Role` and `UserGroup` objects and the
three security tokens, but no `Grant` and no permissions.

A user gets a `Grant` and a `SecurityToken` of its own when it is built. Its `OwnerGrant` gives the
`Role` Owner to that user alone, and its `OwnerSecurityToken` holds that grant. An object that has
a user's `OwnerSecurityToken` among its security tokens gives that user the permissions of Owner
on it.

## Creating objects

Every class has a `CreatePermission`, but this version checks none: an access control list has no
`CanCreate`, and a [push](json-api.md#push) to the JSON API builds an object of any class that its
workspace includes.
When the new object has no security tokens of its own, what the user may then write on it follows
from the grants of the initial `SecurityToken`, because the object is new in the transaction of
the push. In Core's setup those are the grants of Administrators, Creators and Guests.

## Where access is checked

The platform checks access where a user works through a workspace:

- **[The JSON API](json-api.md) of a server** checks it for the user whom the token of the request
  [identifies](authentication.md), and for the workspace of the request. Pulls by id or extent
  follow the checks in [What a pull may read](#what-a-pull-may-read). A sync sends only the roles
  that the user can read. A push writes a role only when the user can write it, and an invoke
  runs a method only when the user can execute it.
- **The Local workspace adapter,** which runs a workspace in the process of the database, makes
  the same access checks on a pull, the writes of a push and the methods of an invoke; a .NET
  session sends no dependencies. Its records hold only the roles that the user may read, and leave
  out of a role the objects that a pull leaves out. For a to-many role on an existing object, a
  push adds or removes only the objects that the session added or removed. Members that the records
  leave out stay in the role. If the user can write this collection but cannot read it, the push
  only adds members.
- **A session of a workspace** answers `CanRead`, `CanWrite` and `CanExecute` from the records
  that its pulls brought. A derived role with an active workspace rule returns the value the rule
  computes even when `CanRead` is false. Otherwise, the session treats an unreadable role as empty.
  It leaves out a write when `CanWrite` is false.
  [The workspace](workspace.md#what-the-user-may-read-and-write) explains how the typed properties
  behave.
- **A mask hides an object.** The configuration's `WorkspaceMask` can name a role type for a
  class. A pull leaves out an object of that class when the user cannot read that role, and so
  does a sync of the JSON API. A pull goes on from no object that it leaves out, as
  [What a pull may read](#what-a-pull-may-read) describes.

Code in the database is not checked. Rules, methods, the setup, the command-line tool and tests
read and write every role through their transaction. To ask what a user may do there, build an
access control list, as the [test of Grant access](grant-access.md#6-test-the-access) does.
A [procedure](pulls.md#procedures) that returns a value with `AddValue` must check permission to
read the roles it uses for that value. Its context provides the access control of the pull.

### What a pull may read

The access control list of the object that holds a role decides whether the user may read it,
as it does for a sync. When a pull follows an association, each object at the other end holds
the role, so the pull checks access on each of those objects. A pull leaves out the objects of
a class outside the workspace and the objects that a mask hides, and it goes on from none of them.

- **A pull by id** of an object that it leaves out answers nothing, as does a pull by an id that
  names no object, so the answer does not tell the two apart.
- **A select, an include and a dependency** follow a role only from an object on which the user
  can read it, and an association only to the objects on which the user can read its role. They
  stop at an object that the pull leaves out. In the sample, a select along
  `Person.WorkItemsWhereAssignee` reaches only the work items whose `Assignee` the user can read.
- **An extent** answers only with the objects on which the user can read every role that its
  predicates, the paths of its predicates and its sorts use, in every operand of a union, an
  intersection, a difference, an `And`, an `Or` or a `Not`. An object on which the user cannot
  read the role of one operand of an `Or` is left out, also when another operand matches. The pull
  leaves out these objects before it pages. A predicate that a missing argument leaves out does not
  count.
- **A nested extent** counts only the objects that the pull does not leave out and on which the
  user can read the roles that the nested extent uses. **A predicate along an association** counts
  only the objects at the other end that the pull does not leave out and on which the user can
  read the role.
- **A predicate on a role** counts an object that the pull leaves out, and an id that names no
  object, as no object. An `Equals` without a role type or an association type, which compares the
  object itself, then matches no object, and its `Not` matches every object.
- **A role in no workspace** cannot be read through a workspace. A pull accepts a predicate or
  sort on such a role, but the extent that requires the role on its own objects is empty. If only
  a nested extent requires the role, the outer extent can still return objects.
- **A prepared extent** is checked in the same way.

## Where this is implemented

- The model: `dotnet/Core/Repository/Domain/Core/Security`, with `Object` in
  `dotnet/Core/Repository/Domain/Core/Common`.
- `Security`, `Roles`, `UserGroups`, `Grants` and `SecurityTokens` are in
  `dotnet/Core/Database/Domain/Core/Security`. Its folder `AccessControl` holds
  `DatabaseAccessControl` and `WorkspaceAccessControl` with their lists. `UserExtensions`, next to
  them, gives a user its `OwnerGrant` and `OwnerSecurityToken`.
- `Permissions`, which implements `IPermissions`, and the security service `Security` are in
  `dotnet/Core/Database/Configuration/Core/Database`.
- `GrantEffectiveUsersRule`, `GrantEffectivePermissionsRule` and `SecurityTokenSecurityStampRule`
  are in `dotnet/Core/Database/Domain/Core/Rules`.
- The JSON API is in `dotnet/Core/Database/Server/Core/Api/Json`, and the responses that check
  access in `dotnet/System/Database/Allors.Database.Workspace.Json`. The checks of a pull are in
  `dotnet/System/Database/Allors.Database.Workspace/Data`: `ExtentAccess` for an extent,
  `SelectExtension` for a select, `NodeExtensions` for an include and `PullDependencies` for the
  dependencies. The Local workspace adapter is in
  `dotnet/System/Workspace/Adapters/Allors.Workspace.Adapters.Local`.
- The `Strategy` of a session, in
  `dotnet/System/Workspace/Adapters/Allors.Workspace.Adapters/Session` and in
  `typescript/modules/libs/system/workspace/adapters/src/lib/session`, reads and writes a role
  with `Origin.Session` without a permission.
- In `dotnet/Core/Database/Domain.Tests/Domain/Security`, `DatabaseAccessControlListsTests`,
  `WorkspaceAccessControlListsTests`, `WorkspaceMaskTests`, `DelegateAccessGrantTests` and
  `DelegateAccessRevocationTests` check the access control lists of the platform's test domain;
  `PermissionTests` checks `Sync`, and `AccessControlTests` the errors of a `Grant` without a
  `Role` or without users. `SecurityTests`, in `sample/Database/Domain.Tests`, checks the access
  control lists of the sample application.
- `PullSecurityTests`, in `dotnet/Core/Database/Server.Local.Tests/Json/Pull`, checks what a pull
  of the JSON API may read. The `SecurityTests` in `dotnet/Core/Workspace/Tests/Tests` check access
  through both workspace adapters, and those in `dotnet/Core/Workspace/Tests.Local/Tests` what a
  pull of the Local adapter may read. `PushTests`, next to them, checks a push to a role that the
  user cannot read and to a role that holds objects that the records leave out.

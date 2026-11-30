---
title: "The database adapters"
description: "How the Memory, Snapshot, SqlClient and Npgsql adapters implement the database: where each keeps the population, how its transactions meet, how a program chooses one, what the SQL adapters check and need, and where the adapters differ."
audience: "Users"
kind: "Explanation"
status: "Current"
---

> **Status: Current.** [Where this is implemented](#where-this-is-implemented) names the code and
> the tests.

The database of an application is an `IDatabase`, and a database adapter implements it. The
domain, its rules and the programs that use them call the same API on every adapter: they create
transactions, create and change objects, run extents, derive and commit. The adapter decides where
the population lives, how transactions see each other's work, and what a program has to set up
before its first transaction. [Terminology](terminology.md#adapters) tells these adapters apart
from those of the workspace.

## Four adapters

| Adapter | Keeps the population | Transactions | Chosen by |
| --- | --- | --- | --- |
| Memory | In the memory of the process, until the process ends. | One: `CreateTransaction()` returns the same transaction every time. | The code that creates it, as the domain tests of the sample do. |
| Snapshot | In the memory of the process, until the process ends. | Many, also on several threads. Each reads a snapshot of what was committed. | The setting `adapter`: `snapshot`. |
| SqlClient | In a database of SQL Server. | Many, also in several processes. Each is a snapshot transaction of the server. | The setting `adapter`: `sqlclient`, with a connection string. |
| Npgsql | In a database of PostgreSQL. | As on SqlClient. | The setting `adapter`: `npgsql`, with a connection string. |

[A transaction holds the work](objects-and-relations.md#a-transaction-holds-the-work) says when a
transaction of each adapter takes its view of the database, and when a commit fails because
another transaction changed the same object.

### Memory

The Memory adapter keeps one transaction over one population. Nothing else can commit in between,
so no commit fails on a conflict, and nothing has to be installed or started. That suits the
domain tests: the tests of a rule, an extent or the setup, which build a population and look at
it. The domain tests of the sample, and those of Core, run on it unless they are told otherwise.

A program cannot run on it. The setting `adapter` does not offer it, and a program that asks for
`memory` stops with a `NotImplementedException`.

### Snapshot

The Snapshot adapter also keeps the population in memory, but transactions share it, as they share
a database on a server. A transaction works on the snapshot that was current when it started, or
when it last committed or rolled back, and keeps its changes to itself until it commits. Commits
run one at a time, and each publishes a new snapshot. A commit that changes or deletes an object
that another transaction changed or deleted after this one read it fails with a
`ConcurrencyException`, a `DbException` as the conflict of a server is.

That makes it the adapter for the tests of programs, which use several transactions at once: the
tests of the sample's command-line tool, server and workspace, and the Core and TypeScript suites
of the platform. A suite that passes on it does not hide a write conflict. Its population ends
with the process: each run of the command-line tool on the Snapshot adapter starts with an empty
database, as [The command-line tool](command-line-tool.md#adapters) describes.

### SqlClient and Npgsql

The SqlClient adapter for SQL Server and the Npgsql adapter for PostgreSQL, together the SQL
adapters, keep the population in a database of the server, where it outlives every process. A
server and the command-line tool of an application reach the same database through the same
connection string. Each transaction is a snapshot transaction of the server, on a connection of
its own.

The adapters create the tables of the population themselves, from the model, in the schema
`allors` of the database. They name the tables, the columns and the indexes after the ids of the
model, and they own every table whose name starts with `allors_`.
[The database schema](database-schema.md) lists what they create.

## Before the first transaction on a SQL adapter

The model of a program and the tables of its database have to match, and the program cannot tell
that they do from its own code. A database object of a SQL adapter therefore reads the schema
before its first transaction, and refuses the transaction, with an exception, while the schema
does not fit:

- **The tables have to be those of the model.** A table of the model that is missing, a table of
  the adapter that the model lacks, a column that is missing, obsolete or of another type: each
  makes the database object refuse, and its message names the table and the class or the relation
  type that it stands for. When a new version of the model changes what the tables hold, a
  database of the earlier version refuses until it is upgraded, so that a program never reads the
  tables of another model as its own.
- **The indexes have to be there.** A transaction creates no index, so a schema without its
  indexes refuses until they are created, and the message gives the statements that create them.

`Init()` and a load build the tables of the model, after emptying the database. The command
`index` of the [command-line tool](command-line-tool.md) creates the indexes and leaves the rows
as they are. [Before the first transaction](database-schema.md#before-the-first-transaction) lists
what the check compares, and [Upgrade a population](upgrade-a-population.md) brings a population
into the tables of a new version.

The adapters create tables and indexes, but not the database. The command `init` of the
command-line tool creates it through an [admin connection](configuration.md#admin-connections),
and [Host a server](host-a-server.md#2-create-the-database-and-a-user) shows the steps.

## How a program chooses its adapter

A program reads the setting `adapter` and the connection string
`ConnectionStrings:DefaultConnection` of its [configuration](configuration.md#settings) and builds
its database with `DatabaseBuilder`. The program stops, with a message that names the setting,
when `adapter` has no value or names none of the three adapters, and when a SQL adapter has no
connection string. The same program then runs on the Snapshot adapter in a test and on SQL Server
or PostgreSQL in production.

`DatabaseBuilder` also takes the command timeout of the SQL adapters, in seconds: the time that a
statement of a transaction may take before it fails. The sample's command-line tool passes its
option `-t`, the Core test server passes 60 seconds, and the sample's server passes none, so the
default of the database driver applies. A program that creates its database in code, without
`DatabaseBuilder`, sets these choices on the `Configuration` of the adapter, among them the name
of the schema.

The domain tests of the sample create their database themselves: on the Memory adapter, or on the
adapter that the variable `ALLORS_TEST_ADAPTER` names, without reading the configuration of the
application. [Test on PostgreSQL or SQL Server](test-on-postgresql-or-sql-server.md) shows how.

## Where the adapters differ

The adapters implement one API, and the shared tests of the platform run on all four. Where an
adapter departs from the others, a test on the Memory or the Snapshot adapter does not show what
SQL Server or PostgreSQL will do:

- **Sorting.** The adapters put the objects that have nothing in the role of a sort in different
  places; [Sort](extents.md#sort) says where.
- **Filters and combined extents.** `AddLike` with an empty pattern, a backslash or a value of
  several lines, the comparison of strings on SQL Server, and an extent used as an operand of two
  operations differ between the adapters. [Filter](extents.md#filter) and
  [Combine extents](extents.md#combine-extents) give the advice, and issue
  [#405](https://github.com/allors/allors3/issues/405) the details.
- **Change sets.** A binary role that gets another array with the same bytes is a change on the
  Memory and the SQL adapters, and none on the Snapshot adapter, as
  [Change sets](objects-and-relations.md#change-sets) says. After add, remove and add on a role
  that holds several objects, the SQL adapters report no change: issue
  [#401](https://github.com/allors/allors3/issues/401).
- **Loading.** When a file holds a role with two associations where the model allows one, the
  adapters keep different associations;
  [A file of an earlier model](populations.md#a-file-of-an-earlier-model) and issue
  [#339](https://github.com/allors/allors3/issues/339) say more.
- **Indexes.** Only the SQL adapters create indexes, so `[Indexed]` changes nothing on the Memory
  and the Snapshot adapters.

The SQL adapters also have limits that the Memory and the Snapshot adapters do not share. Open
issues record them, among them how many statements deleting an object takes
([#386](https://github.com/allors/allors3/issues/386)), whether a role that holds many objects is
loaded whole to answer an existence check ([#433](https://github.com/allors/allors3/issues/433)),
and what a commit after a failed flush stores
([#412](https://github.com/allors/allors3/issues/412)).

To check a rule, an extent or a setup on the adapter of production, run the domain tests on it, as
[Test on PostgreSQL or SQL Server](test-on-postgresql-or-sql-server.md) shows.

## Where this is implemented

- `IDatabase` and `ITransaction` are in `dotnet/System/Database/Allors.Database`. The adapters are
  in `dotnet/System/Database/Adapters`: `Allors.Database.Adapters.Memory`,
  `Allors.Database.Adapters.Snapshot`, `Allors.Database.Adapters.Sql` with what the two SQL
  adapters share, `Allors.Database.Adapters.Sql.SqlClient` and
  `Allors.Database.Adapters.Sql.Npgsql`. `Allors.Database.Adapters` holds what all four share,
  such as the checks of the values of unit roles.
- `DatabaseBuilder`, in `dotnet/System/Database/Adapters/Allors.Database.Builder`, builds the
  database that the setting `adapter` names. `DatabaseBuilderTests`, in
  `dotnet/Core/Database/Server.Local.Tests`, checks the values that it accepts and refuses.
- The shared adapter tests are in `dotnet/System/Database/Adapters/Tests.Static/Static`, and the
  folders `Memory`, `Snapshot`, `Sql/SqlClient` and `Sql/Npgsql` next to them run them on each
  adapter. [Build and test](internals/build-and-test.md#run-a-suite) names the suite of each
  adapter.
</content>
</invoke>

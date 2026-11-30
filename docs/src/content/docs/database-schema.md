---
title: "The database schema"
description: "What the SqlClient and Npgsql adapters create for a model on SQL Server and PostgreSQL: the names, the tables, their columns and types, the keys and indexes, the table types of SQL Server, what a database object checks before its first transaction, and what Init and the command index change."
audience: "Users"
kind: "Reference"
status: "Current"
---

> **Status: Current.** [Where this is implemented](#where-this-is-implemented) names the code and
> the tests.

The SqlClient adapter for SQL Server and the Npgsql adapter for PostgreSQL keep a population in
tables that they create from the model. This page lists what they create and how they name it,
what a database object checks before its first transaction, and what `Init()` and the command
`index` change. [The database adapters](database-adapters.md) explains where these two adapters
stand among the others.

An application reads and writes its population through the API. The schema belongs to the
adapters, and a version of the platform can change it: pull request
[#470](https://github.com/allors/allors3/pull/470) renamed every table and index, and the columns
that hold relations, and the changelog says so. SQL of an application that reads these tables,
for a report for example, has to follow such a change.

## The schema

The adapters create their tables in one schema of the database, `allors`. `Init()` creates the
schema when the database lacks it. The property `SchemaName` of the adapters' `Configuration`
names another schema, which the adapter writes in lower case; a program that builds its database
from the setting `adapter`, as the sample's programs do, uses `allors`.

In that schema the adapters own every table whose name starts with `allors_`, and on SQL Server
every table type whose name starts with `allors_t_`. They compare that prefix with the name as the
server stores it, case included: a table named `ALLORS_REPORT` is not theirs. Tables, table types
and other objects of other names stay as they are, and so does every table of another schema,
whatever its name.

## Names

A name carries the ids of the model, not its names: the name of a class or a role can be longer
than a server allows a name to be, and two of them can differ in case only. A name writes the
[id](model.md#ids) of a class, an interface or a relation type as 26 characters: its sixteen bytes
in network
byte order, in the base32hex alphabet of
[RFC 4648](https://www.rfc-editor.org/rfc/rfc4648#section-7), `0` to `9` and `a` to `v`, in lower
case and without padding. A multiplicity takes one letter for each end, the association first,
`o` for one and `m` for many: `oo`, `om`, `mo` or `mm`.

| Name | What it is |
| --- | --- |
| `allors_o` | The objects table. |
| `allors_<class>` | The table of a class. |
| `allors_<relation type>_<multiplicity>` | The table of a relation type. |
| `o`, `c` and `v` | The id, the class and the version of an object, in the objects table; `o` and `c` in the table of a class. |
| `r_<relation type>` | In the table of a class, the column of a unit role. |
| `r_<relation type>_<object type>_<multiplicity>` | In the table of a class, the column of a composite role that holds one object, `oo` or `mo`, with the object type of the role. |
| `a_<relation type>_<object type>_om` | In the table of a class, the column of the association of a one-to-many relation type, with the object type of the association. |
| `a_<object type>` and `r_<object type>` | In the table of a relation type, the columns of the association and of the role, each with its object type. |
| `allors_i_<class>_<relation type>` | The index on a column of the table of a class. |
| `allors_i_<relation type>_r` | The index on the role column of the table of a relation type. |
| `allors_t_…` | On SQL Server, a [table type](#table-types-on-sql-server). |

The server names the primary keys: PostgreSQL as the table followed by `_pkey`, SQL Server as
`PK__`, the first eight characters of the name of the table, `__` and sixteen hexadecimal digits.

In the sample, the class `WorkItem` has the id `8e78ae27-8c39-4bb9-89c5-e5b4f27507c1`. Its table
and three of its columns are:

| Name | What it is |
| --- | --- |
| `allors_hpsas9sc755rj2e5smqf4t87o4` | The table of `WorkItem`. |
| `r_d69agobbd53hb5pq6ph76pqbv8` | The column of the unit role `Title`. |
| `r_3g844ghu3149h7773nl26t7it4` | The column of the unit role `Done`. |
| `r_t5v28v76755dl3bd0mvc98ib88_aqfi3b72h90lh307im4a5dup0s_mo` | The column of the many-to-one role `Assignee`, whose object type is `Person`. Its index is `allors_i_hpsas9sc755rj2e5smqf4t87o4_t5v28v76755dl3bd0mvc98ib88`. |

`Mapping`, in the namespace `Allors.Database.Adapters.Sql`, writes these names from the model:

```csharp
// allors_hpsas9sc755rj2e5smqf4t87o4
var table = Mapping.TableNameFor(m.WorkItem);

// r_d69agobbd53hb5pq6ph76pqbv8
var title = Mapping.RoleColumnNameFor(m.WorkItem.Title.RelationType);
```

Its static members `ObjectsTableName`, `TableNameFor`, `RoleColumnNameFor`,
`AssociationColumnNameFor`, `RelationTableAssociationColumnNameFor`,
`RelationTableRoleColumnNameFor` and `IndexNameFor` give the names of the tables, the columns and
the indexes. The other way round, `ModelId.Decode` gives the id that 26 characters of a name
carry, and `FindById` of the meta population gives the class or the relation type with that id.

## Tables

### The objects table

`allors_o` has a row for every object:

| Column | SQL Server | PostgreSQL | Holds |
| --- | --- | --- | --- |
| `o` | `bigint`, `IDENTITY(1,1)`, the primary key | `bigint`, `GENERATED BY DEFAULT AS IDENTITY`, the primary key | The id of the object. The server numbers a new object. |
| `c` | `uniqueidentifier` | `uuid` | The id of its class. |
| `v` | `bigint` | `bigint` | Its version. |

### The table of a class

`allors_<class>` has a row for every object of the class. Its column `o`, a `bigint` and its
primary key, holds the id of the object, and `c` the id of the class, as in the objects table.
The other columns hold relations of the class:

- **A unit role** of the class, also one that an interface of the class declares, has a column of
  the type of its unit; [the types](#the-types-of-the-columns) are listed below.
- **A composite role that holds one object,** of a one-to-one or a many-to-one relation type, has
  a `bigint` column with the id of that object, in the table of the class of the association.
- **The association of a one-to-many relation type** has a `bigint` column with the id of the
  association, in the table of the class of the role: the role holds several objects, and each of
  them has one association.

A composite relation type has such a column only when each of its ends has one class: a class,
or an interface that one class implements. The others have a table of their own.

### The table of a relation type

`allors_<relation type>_<multiplicity>` holds the relations of a composite relation type that is
many-to-many, or that has an end whose object type is an interface that no class or more than one
class implements. Each relation is a row:

| Column | Type | Holds |
| --- | --- | --- |
| `a_<object type>` | `bigint` | The id of the association. |
| `r_<object type>` | `bigint` | The id of the role. |

The primary key is on the association column when the role holds one object, and on the
association and role columns, in that order, when it holds several.

### The types of the columns

| Unit | SQL Server | PostgreSQL |
| --- | --- | --- |
| `String` | `nvarchar(<size>)`, or `nvarchar(max)` with a size above 4000 or without a limit | `varchar(<size>)`, or `text` with a size above 4000 or without a limit |
| `Integer` | `int` | `integer` |
| `Decimal` | `decimal(<precision>,<scale>)` | `numeric(<precision>,<scale>)` |
| `Float` | `float` | `double precision` |
| `Boolean` | `bit` | `boolean` |
| `DateTime` | `datetime2` | `timestamp` |
| `Unique` | `uniqueidentifier` | `uuid` |
| `Binary` | `varbinary(<size>)`, or `varbinary(max)` with a size above 8000 or without a limit | `bytea` |

The size, the precision and the scale are those of the role, as the
[attributes](model.md#attributes) of its declaration set them: without `[Size]` a `String` has the
size 256 and a `Binary` has no limit, `[Size(-1)]` takes the limit away, and without `[Precision]`
and `[Scale]` a `Decimal` has 19 and 2. A `DateTime` column holds the value in UTC, as
[unit roles](objects-and-relations.md#unit-roles) keep it.

## Indexes

The adapters derive these indexes from the model:

- On the column of every composite relation type: its column in the table of a class, named
  `allors_i_<class>_<relation type>`, or the role column of its own table, named
  `allors_i_<relation type>_r`.
- On the column of every unit role that its declaration marks `[Indexed]`, in the table of each
  class that has the role, except a `String` or a `Binary` role whose size has no limit or is above
  4000, as a `Binary` role without `[Size]` has none.

An index counts as present when an index on the same table leads with the column, whatever its
name and whoever created it. A partial, disabled, invalid or hypothetical index does not count,
nor, on SQL Server, an index other than a clustered or nonclustered rowstore index. An adapter
drops an index only when it has the name of the index of a unit role, leads with the column of
that role, and the role gets no index, as after `[Indexed]` is removed from its declaration. Every
other index stays.

`Init()`, a load, the command `index` of the [command-line tool](command-line-tool.md) and
`EnsureIndexes()` of the database create the indexes that are missing and drop those that the
adapter no longer wants; the command and `EnsureIndexes()` leave the rows as they are. A
transaction creates none: [Before the first transaction](#before-the-first-transaction) says what
it does instead.

## Table types on SQL Server

The SqlClient adapter passes sets of ids, and of relations, to its statements as table-valued
parameters. Their types are in the schema of the adapter:

| Table type | Columns |
| --- | --- |
| `allors_t_o` | `_o bigint` |
| `allors_t_c` | `_a bigint`, `_r bigint` |
| `allors_t_s` | `_a bigint`, `_r nvarchar(max)` |
| `allors_t_i` | `_a bigint`, `_r int` |
| `allors_t_f` | `_a bigint`, `_r float` |
| `allors_t_bo` | `_a bigint`, `_r bit` |
| `allors_t_da` | `_a bigint`, `_r datetime2` |
| `allors_t_u` | `_a bigint`, `_r uniqueidentifier` |
| `allors_t_bi` | `_a bigint`, `_r varbinary(max)` |
| `allors_t_de<precision>_<scale>` | `_a bigint`, `_r decimal(<precision>,<scale>)`, for each precision and scale of a `Decimal` role of the model |

## Before the first transaction

A database object of the SqlClient or Npgsql adapter reads the schema before its first
transaction, and refuses the transaction, with an exception, when the schema does not fit the
model.

1. **The tables.** It compares the tables of the schema and their columns with those of the
   model. It refuses the transaction when a table of the model is missing, when a table whose
   name starts with `allors_` is not one of the model, when a table lacks a column of the model,
   has a column of another type or has a column that the model does not give it, and when the
   table of a relation type has another primary key than its role needs. On PostgreSQL it also
   refuses a deferrable primary key on the table of a relation type whose role holds one object,
   and on SQL Server a table type that is missing or has other columns. A database object reads
   the tables once and keeps what it found. When they fitted, it does not read them again: a
   change by hand after that shows as an error of the server in the statement that it breaks.
   When they did not fit, it refuses every later transaction with the same message, also after
   the tables are repaired by hand or by another program, until `Init()` or a load runs on that
   database object; a new database object, as after a restart of the program, reads them again.
2. **The indexes.** It then reads the indexes, and refuses the transaction while one that the
   adapter wants is missing. While one is missing every transaction reads them again; once they
   are all present, the database object no longer reads them.

The message of a refusal lists the tables under `Missing Tables:`, `Obsolete Tables:` and
`Invalid Tables:`, each with what it is, and under an invalid table each column that differs, as
the model has it or as its name says, with both types for a column of another type, and the
primary key of the table of a relation type when it does not fit. A class or a relation type that
the model lacks shows its id. On SQL Server the table types follow under
`Missing Table Types:` and `Invalid Table Types:`. For the sample, with the column of `Title`
dropped by hand:

```text
Invalid Tables:
- allors.allors_hpsas9sc755rj2e5smqf4t87o4: the table of the class WorkItem
  - r_d69agobbd53hb5pq6ph76pqbv8 is missing: the role of the relation type WorkItem.Title
```

A missing index gives a message that names the command `index` and `EnsureIndexes()`, followed by
a `CREATE INDEX` statement for each index, with a comment that says what the index is for: the
relation type and the class of its table, or the table of the relation type. When another index
has the name of a missing one, in the schema on PostgreSQL or on the same table on SQL Server, the
message names both and asks to drop or rename the other.

A database whose tables do not fit gets them from `Init()` or from a load, which empty it first;
[Upgrade a population](upgrade-a-population.md) brings a population into the tables of a new
version. A database that lacks only indexes gets them from the command `index`, with a login that
may create an index on the tables.

## What Init changes

`Init()` compares the tables with the model, as a database object does before its first
transaction, and then:

- **When the tables, and on SQL Server the table types, fit the model,** it empties the tables in
  one transaction: the objects table, which restarts the numbering of the objects, and every other
  table of the model that holds a row. In the same transaction it creates the indexes that are
  missing. Then it drops the indexes that the adapter no longer wants.
- **Otherwise it builds the schema again.** It creates the schema when the database lacks it. On
  SQL Server it drops every table type whose name starts with `allors_t_`; SQL Server refuses to
  drop a table type that a stored procedure uses, and the rebuild then stops before it has dropped
  a table. It drops every table whose name starts with `allors_`, creates the tables of the model,
  on SQL Server creates the table types, and then creates the indexes.

On SQL Server, `Init()` first allows snapshot isolation in the database,
`ALLOW_SNAPSHOT_ISOLATION`, when it is off: a transaction of the adapter is a snapshot transaction.
A load starts as `Init()` does, without the indexes, loads its rows and then creates the indexes;
[Saving and loading](populations.md#saving-and-loading) says what a load that fails leaves.

## Where this is implemented

- `Mapping` and `ModelId`, in
  `dotnet/System/Database/Adapters/Allors.Database.Adapters.Sql/Schema`, write the names,
  `Validation` there writes the lines of a refusal, and `Indexes` derives the indexes from the
  model, checks them and creates them. `Database`,
  in the folder above, checks the schema and the indexes before the first transaction of a
  database object.
- Each SQL adapter has a folder `Schema`, in `Allors.Database.Adapters.Sql.SqlClient` and
  `Allors.Database.Adapters.Sql.Npgsql`: `Mapping` gives the types of the columns, `Schema` reads
  the catalogue of the server, `Validation` compares it with the model and writes the message,
  `Initialization` empties or builds the tables, and `Indexes` reads, creates and drops the
  indexes. The table types are in the `Mapping` of the SqlClient adapter.
- In `dotnet/System/Database/Adapters/Tests.Static/Static/Sql`, `IndexTest` holds the facts of
  the names, `TheNamesOfTheSchemaCarryTheIdsOfTheModel`, of a relation type whose storage changed,
  `ARelationTypeWhoseStorageHasChangedRefusesTheTransaction`, of a schema changed by hand,
  `InitForgetsThatATransactionWasRefused`, and of the indexes. `InitTest` holds those of `Init()`,
  and the folders `SqlClient` and `Npgsql` the facts of each server, such as the Npgsql
  `ValidationTest`.
</content>
</invoke>

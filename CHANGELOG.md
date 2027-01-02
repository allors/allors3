# Changelog

All notable changes to Allors3 are documented in this file. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project uses
[Semantic Versioning](https://semver.org/). The changelog of the previous line of `main` is on
the archive branch `archive/main-2026-10`; the changelog up to v3.1 remains on the `v3.1` branch.

## [Unreleased]

### Added

- The Snapshot adapter, `Allors.Database.Adapters.Snapshot`: an in-memory database that many
  transactions share, also on different threads, for test runs without a database server (#307).
  A transaction reads the immutable snapshot that was current when it started or when it last
  committed or rolled back, writes to a private overlay and publishes a new snapshot when it
  commits; commits are serialized by one lock. A commit fails with `ConcurrencyException`, a
  `DbException`, when another transaction changed or deleted an object that this transaction
  changed or deleted after it read it, as a database server does under snapshot isolation; a
  change to the other end of a relation is reconciled instead (#311). The adapter saves and loads
  the population format of the other adapters, and `TakeRestorePoint` and `Restore` put a
  population back without reloading it, so a test suite resets its database in memory.
  `DatabaseBuilder` accepts the adapter name `snapshot` without a connection string, and
  `config/snapshot` is a configuration root template for it. The shared adapter tests gain
  `ConcurrencyTest`, which the Snapshot, SqlClient and Npgsql adapters pass alike.
- `Database.EnsureIndexes()` of `Allors.Database.Adapters.Sql`, which brings the indexes of the
  schema to what the adapter wants, and the `index` command of Core's command-line tool, which
  calls it. For an adapter that keeps no indexes the command does nothing (#388).
- The documentation website of the 3.2 line. `docs/` holds an Astro and Starlight website that
  documents `main`, with a Markdown export of every page and an agent index, published at
  `https://docs.allors.com/allors3/` by a manual run of the Documentation workflow. Its pages are
  the home of the facts that the root of the repository held: `README.md` is an introduction that
  links to them, and `ARCHITECTURE.md` is gone, replaced by the pages Domains and Architecture. The
  first website, with the pages of the previous line, stays on `archive/main-2026-10` (#387).
- `LikePattern.Escape`, in `Allors.Shared`, and `escapeLike`, in `@allors/system/workspace/domain`.
  Each gives the pattern that matches a text itself, with a backslash before every backslash, `%`
  and `_` of the text, for `AddLike` and for the `Like` predicate of a pull (#587).

### Changed

- `main` restarts from `0e907fea68`, the platform state of 8 May 2026 that a downstream
  application inlined and runs in production, and takes over that application's changes to
  System and Core: environment variables that win over the settings file; a password policy of 12
  characters with 4 distinct ones; a self-service password change that requires the current
  password and rotates the security stamp; SQL Server test provisioning from the admin connection
  in `ALLORS_SQLCLIENT`; the adapters-json fix for the permissions a concurrent pull left pending;
  and dependency updates.
  The previous line of `main`, up to 27 October 2026, is kept on `archive/main-2026-10`. The
  fixes released on `v3.1` after 8 May 2026 and the archived work are to be ported in later pull
  requests.
- Settings come from one file below a mandatory configuration root. A program names its domain
  and reads `appsettings.json` in the folder of that name below the folder that
  `ALLORS_CONFIG_ROOT` names; environment variables override the file. A program stops with a
  message when the variable is not set or is not an absolute path, and when the file does not
  exist. Merge files for an environment, an operating system or an individual program into the
  domain's `appsettings.json`. Use that spelling on case-sensitive file systems, where
  `appSettings.json` names a different file. The tests that read settings and the Nuke build
  take the configuration root from the variable. The build stops before running a target if the
  variable is unset or the command still passes `--provider`. For example, remove
  `--provider snapshot` and set `ALLORS_CONFIG_ROOT` to the absolute path of `config/snapshot`.
  Each template under `config/` holds `core/appsettings.json`, and `config/snapshot` holds
  `custom/appsettings.json` as well, for the tests that run the sample's command-line tool and
  server. The admin connection is read from `ALLORS_SQLCLIENT` or `ALLORS_NPGSQL` only:
  `ALLORS_TEST_SQLCLIENT_CONNECTION` and `ALLORS_TEST_NPGSQL_CONNECTION` are no longer read, and
  SQL Server does not fall back to LocalDB on Windows, which is named in `ALLORS_SQLCLIENT` like
  any other server (#482).
- With the template `config/snapshot` as the configuration root the Core and TypeScript suites run
  on the Snapshot adapter and need no database server (#314). The local workspace tests build
  their database from the configuration root instead of constructing a Memory database (#317),
  the remote API tests create their users through the
  test-only `Test/CreateUser` of the Core test server instead of a database connection of their own
  (#316), and the shared pull tests compare the objects of a pull without sorting regardless of
  their order (#318). Every Core and TypeScript suite now runs on the Snapshot adapter, on SQL
  Server and on PostgreSQL. The Core domain tests run on the Memory adapter, the adapter for a
  single transaction over a population, unless the configuration root names SQL Server or PostgreSQL
  (#320).
- The SqlClient adapter suite skips its provisioning theory, which creates a SQL Server login, when
  the admin connection names LocalDB, which accepts Windows authentication only (#320).
- CI runs every suite as a job of its own, in tiers (#320). A pull request, whatever its base branch
  (#321), and a push to `main` run on Linux the adapter suites, those of SQL Server and PostgreSQL
  against service containers, and the Core database, Core workspace and TypeScript suites on the
  Snapshot adapter. A push to `main` runs those Core and TypeScript suites on SQL Server and
  PostgreSQL as well. A nightly workflow, which also starts on demand, runs every suite on Windows:
  the adapter suites, and the Core and TypeScript suites on the Snapshot adapter, on SQL Server
  LocalDB and on PostgreSQL. The aggregate check `CI result` stands for the suites of a pull request
  and of a push; a change that touches only documentation skips them: the files under `docs/`, the
  documentation workflow, and `AGENTS.md`, `CHANGELOG.md` and `README.md` at the root. A push to a
  `feature/` or `issue/` branch no longer starts a run of its own: a branch runs through its pull
  request, or on demand.
- Nerdbank.GitVersioning versions the line as `3.2.0-alpha.{height}`, with public-release
  versions on `main` and the `v*` branches.
- The TypeScript workspace runs on nx 23, jest 30 and TypeScript 6 and depends on cross-fetch and
  tslib only.
- Dependabot keeps the GitHub Actions of the workflows current, in one grouped pull request a week.
- The PostgreSQL adapter tests take their admin connection from `ALLORS_NPGSQL`, as the SQL Server
  tests take theirs from `ALLORS_SQLCLIENT`, and create their databases through `Provisioning` in
  `Allors.Database.Adapters.Sql.Npgsql` (#80, released on `v3.1` in June 2026). The account
  `postgres` with the password `root` on `localhost` is no longer built in, and CI's PostgreSQL
  service runs as the user `allors`.
- The SqlClient adapter sends its statements itself. The 27 commands that called a stored procedure
  send a statement with the same parameters: the statement that their procedure held, except for the
  creation of several objects in one call, `ITransaction.Create(class, count)`, which sends one
  `INSERT` with two `OUTPUT` clauses where its procedure filled a table variable in a loop. SQL
  Server accepts that statement only when the table of the class has no enabled trigger, foreign key
  or check constraint and the objects table no enabled insert trigger; the adapter creates none of
  these. The members `ProcedureNameFor…` of `Mapping` in `Allors.Database.Adapters.Sql` are named
  `CommandTextFor…`, and those of the SqlClient adapter hold statements (#366).
- The Npgsql adapter prepares its commands. A transaction has 27 commands that are not extents: they
  create, instantiate and delete objects, read and write roles, read associations, read and update
  versions, and prefetch. Each of them is prepared when it is first executed, so that PostgreSQL
  parses and plans it once for a connection instead of at every execution. Npgsql keeps a prepared
  statement for as long as its physical connection lives: a later transaction that gets the
  connection from the pool finds the statement there, and the server holds it for that long as
  well. That includes the `UPDATE` for the unit roles that changed together on one object, which is
  a statement of its own for every combination of those roles. The statements of an extent, of a
  load and of a save are not prepared. `Init` closes the pooled connections of its connection
  string after it has recreated the schema, because a statement that was prepared for the earlier
  schema fails once the type of its result has changed. `ICommand` of
  `Allors.Database.Adapters.Sql` has the new member `Prepare()`, which `Commands` and `Prefetcher`
  call for every command that they create, and which another implementation of `ICommand` has to
  add. The SqlClient adapter does nothing in it (#370).
- The Npgsql adapter sends its statements itself and calls no function of the schema. The 25
  commands of a transaction that called a function send the statement that their function held,
  with the same parameters and with an array behind a sub-select, `UNNEST((SELECT :p_arr_o))`, so
  that PostgreSQL plans the statement without the values of the array. The lookup of a to-one role
  or association sends the `SELECT` of its function. The creation of an object, the creation of
  several objects in one call, `ITransaction.Create(class, count)`, and the deletion of an object,
  whose functions held more than one statement, each send one statement with a data-modifying
  `WITH`. A load sends the statements for its relations with their arrays as they are: each of
  them runs once, with all the relations that it sets. The `CommandTextFor…` members of the
  adapter's `Mapping` hold statements, as in the SqlClient adapter (#378).
- The SqlClient and Npgsql adapters ensure the indexes of their schema, where they created them
  only when `Init` built the tables. `EnsureIndexes()` reads the indexes of the schema, creates
  the ones that are missing and drops the ones of the adapter that it no longer wants. `Init`
  ensures the indexes after building the schema. When it empties a valid schema, it creates the
  missing indexes in the same transaction so an index failure rolls back the truncation. It drops
  leftover indexes after the commit. `Load` ensures the indexes after loading the rows. When a
  load fails, the database is emptied again and its indexes are ensured, and the error of the
  load is thrown; when that recovery fails as well, an `AggregateException` holds both errors,
  the error of the load first. A database
  object reads the indexes of the schema before its first transaction, and while one is
  missing no transaction opens and the message names the `index` command, `EnsureIndexes()` and
  the statements to run. So an index that the schema lacks, because its relation type was marked
  as indexed after the tables were created or because somebody dropped it, is reported at the
  next start; before, the schema counted as valid without it and `Init` did not bring it back. An
  index counts as present by its table and the column that it leads with, so an index that
  somebody else created is accepted. An index is dropped only when it has the name that the
  adapter gives to an index for a unit role and that role is not marked as indexed; an index on a
  composite relation is never dropped. `EnsureIndexes()` builds each missing index in its own
  transaction. Both it and `Init` use a schema lock (`pg_advisory_xact_lock` or `sp_getapplock`)
  and build indexes without a command timeout. While an index is built, writes to its table wait,
  and on SQL Server a snapshot transaction that was open fails when it next uses that table.
  A deployment can schedule this work with the `index` command or a call of `EnsureIndexes()`.
  When `EnsureIndexes()` can not create an index, for example because
  the login does not own the table, it throws and the message names the statements to run, and
  an `Init` or a `Load` that called it fails with that exception. A database that lacked an index
  started before this change, and now refuses to until it has the index (#388, #437).
- `Init` of the SqlClient and Npgsql adapters empties a valid schema in one transaction and
  truncates only the tables that hold data, where it truncated every table, each in a transaction
  of its own. An `Init` that fails has changed nothing; before, it left the tables that it had
  reached empty, the objects table first. The objects table is truncated whatever it holds, so the
  numbering of the objects starts again as before. On PostgreSQL `Init` locks every table of the
  adapter, `LOCK TABLE … IN ACCESS EXCLUSIVE MODE`, and then truncates in one statement the tables
  whose file holds a page, and whatever its size every table that has partitions or children or
  that uses another access method than `heap`. PostgreSQL gives a truncated table and each of its
  indexes a new file, so an `Init` of a database that holds little data no longer creates a file
  for every table and index of the schema. On SQL Server one batch truncates each table that holds
  a row, and looks for that row under an exclusive lock on the table, `WITH (TABLOCKX)`, so that it
  waits for a row that another transaction has not committed, also with read committed snapshot
  on. `Init` keeps its lock on each table until it ends, where it let go of a table after the
  truncate. A transaction that is in flight, holds one of the tables and then asks for one that
  `Init` holds ends in a deadlock with it, and the server ends one of the two. The command timeout
  of the connection string bounds the wait for all tables together, where each table had its own.
  On PostgreSQL the transaction takes room in the lock table of the server, which all sessions
  share: a lock for every table of the adapter and for the sequence of the objects table, and for
  a table that is truncated also for each of its indexes, for its TOAST table and for the index of
  that table. PostgreSQL has room for `max_locks_per_transaction` × (`max_connections` +
  `max_prepared_transactions`) locked objects, 6,400 with its defaults; before, `Init` held the
  locks of one table at a time. When the room runs out PostgreSQL refuses a lock with
  `out of shared memory`, and `Init` fails: raise `max_locks_per_transaction`, which takes a
  restart of the server. On SQL Server `Init` asks for the state of snapshot isolation and sends
  the batch that switches it on only when it is off (#392).
- The Npgsql adapter reads its schema from the catalogue of PostgreSQL, `pg_namespace`, `pg_class`,
  `pg_attribute` and `pg_type`, where it read the views `schemata`, `tables` and `columns` of
  `information_schema`. It is the read of the validation, which `Init` starts with and which a
  database object does before its first transaction. The read keeps the conditions of the views, so
  the validation sees what it saw: a schema that the login owns or may use, the base tables and the
  columns that the login owns or may touch, and for a column of a domain the type that the domain
  is made of. The query on the views joined `tables` and `columns` on the name of the table, which
  can take PostgreSQL through the columns of the whole schema once for every table (#394).
- The SqlClient and Npgsql adapters give every composite relation an index, where they gave one
  only to a composite relation that the domain marks as indexed. The index is on the column of the
  relation in the table of a class, or on the role column of the table of the relation. The
  adapters look rows up by these columns themselves: to read an association or a one-to-many role,
  to delete an object, and to find the object that has a role before they set a one-to-one role or
  add to a one-to-many role. `[Indexed]` stays the hint of the modeller for a unit role, which gets
  an index only when it is marked; on a composite relation the mark no longer changes anything in
  these adapters. A database that was created before this change lacks these indexes and has the
  table names of before #470: it needs the upgrade that #470 describes, whose load creates the
  indexes. A transaction opens only when the schema has every index that the adapter wants (#388,
  #437): when these indexes change and the database stays, give it its indexes at deployment, with
  the `index` command or a call of `EnsureIndexes()`, and with a login that may create an index on
  the tables. Creating an object and writing a relation now maintain these indexes as well, and the
  indexes take room in the database (#417).
- The SqlClient and Npgsql adapters name the tables, the columns and the indexes of their schema by
  the ids of the model, where they built each name from the names of the classes and the roles. An
  id in a name is the sixteen bytes of the id in network byte order, in the base32hex alphabet of
  RFC 4648, in lower case and without padding, which takes 26 characters. The name of every table
  and index starts with `allors_`, and on SQL Server the name of every table type with `allors_t_`.
  The objects table is `allors_o` and the table of a class `allors_<class>`. The table of a
  relation type is `allors_<relation type>_<multiplicity>`, where the multiplicity is one letter
  for each end, `o` for one and `m` for many, the association first, and its columns are
  `a_<object type>` and `r_<object type>`, with the object types of the association and of the
  role, where they were `a` and `r`. A column of the table of a class holds one end of its relation
  type, and its name says which: `r_<relation type>` a unit role,
  `r_<relation type>_<object type>_<multiplicity>` a composite role, `oo` or `mo`, and
  `a_<relation type>_<object type>_om` the association of a one-to-many relation, each with the
  object type of its end. The index on such a column is `allors_i_<class>_<relation type>`, with
  the class of the table, and the index on the role column of the table of a relation type
  `allors_i_<relation type>_r`. The server names the primary keys. The columns `o`, `c` and `v`
  keep their names, and the longest name has 62 characters. The names of the model no longer reach
  the server, which ends three failures. Two relation types whose full names differ only in case got
  one table or one index name, and `Init` failed (#422). PostgreSQL keeps 63 bytes of a name: a
  table or a column with a longer name was created under the cut name, after which no transaction
  opened, and two names of tables, columns, keys or indexes that were equal in their first 63 bytes
  made `Init` fail. SQL Server refused a name above 128 characters, and `Init` failed (#407, #416).
  A relation type keeps its id when its multiplicity or the object type at one of its ends changes,
  or when it leaves the database, and the names of its table or its columns change with it. The
  validation compares the schema with the model in full: besides a missing table or column and a
  column of another type, it refuses a table whose name starts with `allors_` and that the model
  lacks, a column that a table should not have, a key of the table of a relation type that does not
  fit its multiplicity, and on PostgreSQL a deferrable key of the table of a relation type whose
  role holds one object. A database whose storage no longer fitted the model opened before: a
  relation type that let a role have one association where it had several, that gave its role
  another object type, that left the database, or whose table kept its name under another multiplicity,
  and an earlier model in a database that a later one had loaded in place. A database with such a
  deferrable key opened as well, after which every write of the role failed with `55000` and `Init`
  kept the key. On PostgreSQL the validation also reads a table without columns, which its read,
  like the query on the views before it, left out: a table of the model whose columns were all
  dropped was reported missing, and `Init` dropped the other tables and failed with `42P07`.
  A table or a column no
  longer says what it is, so a message names the class or the relation type next to it: the lines
  of `Missing Tables`, `Obsolete Tables` and `Invalid Tables`, under an invalid table each column
  that differs with the relation type, the multiplicity and the object type that it holds, the
  statements for the indexes that a schema lacks, and the message for an index name that is taken.
  `Init` drops every table whose name starts with `allors_` before it builds the schema again, where
  it dropped the tables of the model, and on SQL Server every table type whose name starts with
  `allors_t_`, where it dropped every table type of the schema. A database that an earlier version
  built has none of these tables: no transaction opens, and the message lists them as missing. Save
  the population with the earlier version, create a new database and load the file there with this
  version; the page Upgrade a population has the steps. A load into the database of the earlier
  version builds the tables of this version next to the earlier ones, which keep their rows. In
  `Mapping` of `Allors.Database.Adapters.Sql`, `RelationTableAssociationColumnNameFor` and
  `RelationTableRoleColumnNameFor` name the columns of the table of a relation type, where the
  constants `ColumnNameForAssociation` and `ColumnNameForRole` did, and `AliasForAssociation` and
  `AliasForRole` are the names that a statement gives to the ends of a relation. SQL that reads the
  tables of the adapter directly has to follow the new names (#418, #470).
- On the SqlClient and Npgsql adapters a database object refuses its first transaction when a table
  of the adapter is not as `Init` creates it. That is a table with a trigger, a constraint next to
  its primary key, a unique index, on PostgreSQL a rule, a policy or row level security, or on SQL
  Server a security policy; a column outside the primary key that does not allow `NULL`, and a
  column that has a default, is generated or computed, is masked, or is an identity column other
  than the id of the objects table, on PostgreSQL also through the domain of the column, with the
  check constraints of the domain; an objects table whose id is no identity column, or one that
  does not start at 1 and count up by 1, on PostgreSQL also one that cycles; an objects table or a
  table of a class whose primary key is not on that id; on PostgreSQL an unlogged table, and a
  partition in whatever schema that is unlogged, does not allow `NULL` in a column where its table
  does, or carries a row trigger, a constraint or a unique index of its own; and on SQL Server a
  database that does not allow snapshot isolation. Such a schema counted as valid. A write then
  failed, or a new object read a default as its role. With an `INSTEAD OF` trigger or a security
  policy on SQL Server a commit succeeded while the row of the new object was gone. After a crash
  PostgreSQL had emptied an unlogged objects table while the tables of the classes kept their rows,
  and a new object took the id of a lost one. An identity that started at 0 gave the first object
  the id 0, which is no object. On SQL Server a login is refused as well, by a transaction and by
  `Init`, when it may not see every security policy: without `VIEW DEFINITION` on the database, or
  with a denial of `VIEW DEFINITION`, `VIEW SECURITY DEFINITION` or `CONTROL` on a schema or an
  object, unless it is the owner of the database or a member of `db_owner`. The message
  names each of these under its table, and `Init` builds such a schema again: on PostgreSQL it
  drops its tables in one statement, and on SQL Server it first drops the foreign keys on its
  tables, so that a foreign key between two of them no longer stops it. An index that is not
  unique, a partitioned table, a table with a child and a foreign key from another table are
  accepted as before (#472, #476).
- The Memory and Snapshot adapters read the `IEnumerable<IObject>` given to `AddContainedIn` when
  the first object in an extent scan reaches a predicate with that input. They reuse the resulting
  set for the rest of the scan, in every `AddContainedIn` of the extent that is given the same
  input. Previously they read the input for every object that reached the predicate, so
  an input that yields different objects on successive reads can now produce different matches.
  In a Release build, scanning 10,000 objects with a list of 10,000 took 3 to 16 ms, down from
  1.5 to 1.9 s (#520).
- When the SqlClient and Npgsql adapters prefetch a role of an object of a class that
  `DefaultCacheFactory.ExcludedClasses` leaves out of the cache, a read of the role afterwards uses
  what the prefetch read. Previously such a read sent a statement for that object (#550, #558).
- For the objects whose records it brings into its connection, a pull of the Local workspace
  adapter reads the roles per class. Roles that the user may read on the same objects of a class
  share one prefetch. Previously the pull read the roles object by object. The first pull of an
  extent of 2,004 objects executed 20,105 commands, down from 128,264, and took 3,190 ms on
  PostgreSQL and 4,103 ms on SQL Server, down from 16,602 ms and 19,967 ms (#529, #532).
- When the SqlClient and Npgsql adapters prefetch a one-to-many role that they keep in a column of
  a class table, they cache the role as empty for each object that holds no object in it.
  Previously they cached nothing for such an object, and a read of the role afterwards sent a
  statement for that object alone. Through the JSON API, the first sync of 2,000 objects that held
  nothing in eight such roles executed 75 commands, down from 16,075, and took 564 to 608 ms on
  PostgreSQL and 912 to 914 ms on SQL Server, down from 1,935 to 1,959 ms and 2,741 to 2,835 ms
  (#530, #535).
- For each collection, a pull of the Local workspace adapter prefetches the roles `SecurityTokens`
  and `Revocations` of the objects that it collects. Previously the SqlClient and Npgsql adapters
  read them in two statements for each object. With the two changes above, the first pull of that
  extent of 2,004 objects executed 74 commands, down from 4,079, and took 748 to 749 ms on
  PostgreSQL and 1,078 to 1,087 ms on SQL Server, down from 1,088 to 1,118 ms and 1,510 to
  1,557 ms (#531, #536).
- A composite of `Allors.Database.Meta` hands out its supertypes, association types, role types and
  method types, and an interface its classes and subtypes, as read-only collections of the public
  interface and of the interface that the implementation uses. The LINQ calls `Contains(value)`,
  `Count()`, `Any()` and `ToArray()` use the collection directly. Previously a composite handed out
  the `HashSet` that it keeps, and a call by the public interface, such as
  `Supertypes.Contains(@interface)`, walked the set and allocated an enumerator of 40 bytes unless
  the set was empty. A cast of one of these sequences to `HashSet<…>`, `ISet<…>` or
  `IReadOnlySet<…>` now fails, and a cast to `ICollection<…>` gives a read-only collection whose
  `Add`, `Remove` and `Clear` throw `NotSupportedException`; previously the cast to
  `ICollection<…>` of the implementation's interface gave the set that the composite answers from.
  The declared types of the properties and the order of a walk are unchanged. In a Release build
  on Core's test model, `Contains` for an object that a set of 58 holds took 23 ns, down from
  406 ns, and `Count()` on a set of 43 took 5 ns, down from 254 ns (#555).
- The JSON API refuses a pull in `l` with HTTP 400 when an object type or relation uses an unknown
  model tag or a tag of the wrong kind. The type of a pull by id, an extent or an `InstanceOf`
  predicate must have a class in the workspace, including when a parameter supplies the type for
  `InstanceOf`. A select's `OfType` can name any class or interface in the model. HTTP 400 also
  applies to a `Like`, `Between`, `GreaterThan` or `LessThan` without a role, an `Equals` on a role
  or association that holds several objects, a `Contains` on one that holds one object, or an
  `Exists` with a parameter. The body names what the server refused, also outside the environment
  `Development`. Most of these pulls got HTTP 500 before. A pull of a type outside the workspace was
  answered without its objects, and an `Exists` with a missing argument was left out. The Local
  workspace adapter throws a `NotSupportedException` when it evaluates an `Exists` with a
  `Parameter`. It omits the predicate when the arguments dictionary lacks the parameter or a
  dependency. A pull by an id that names no object answers nothing, where the JSON API answered HTTP
  500 and the Local adapter threw an `Exception`. In a pull by id, a to-one select that reaches no
  object ends the results of the pull and keeps the results before it; the next result failed with
  an `ArgumentNullException`. A select leaves out a branch that reaches no object, where the Local
  adapter threw an exception. The Local adapter pages the objects that a pull may return, as the
  JSON API does: it paged first and then left out the objects of a class outside the workspace, so
  a page could hold fewer objects than `Take`. Its records leave
  out of a role the objects that a pull leaves out, where reading such a role threw
  `Strategy is not in Session.`, and a push changes a role that holds several objects only by the
  objects that the session added to it or removed from it, where it set the role to the objects that
  the session held. In `Allors.Database.Workspace`,
  `IAccessControl` has the new member `HasCachedAccessControlList`,
  which answers `false` unless an implementation overrides it. `SelectExtension.Get` and both
  `NodeExtensions.Resolve` take the `include` of the pull, without a default, and `ExtentAccess`,
  `PullDependencies` and `SelectExtension.PrefetchAssociations` are new. `InvalidRequestException`,
  `ExceptionHandler.StatusCode`, and the constructor of `FromJson` and the overload of
  `Extensions.FromJson` that take the classes of the workspace are new as well
  (GHSA-x5g2-qgqw-f729, #565).
- `AddLike`, and with it the `Like` predicate of a pull, reads a pattern alike on every database
  adapter, with the backslash as the escape character. A backslash makes the character after it
  stand for itself: `100\%` matches the value `100%`, `\\` matches one backslash and `a\b` matches
  `ab`. A backslash at the end of the pattern stands for itself. The Memory, Snapshot and SqlClient
  adapters took a backslash in a pattern as a backslash, so a pattern that has to match a backslash
  now needs two. The Npgsql adapter already read the backslash this way; there only a pattern that
  ends in a single backslash changes, for which PostgreSQL could fail the statement. On the Memory
  and Snapshot adapters `%` and `_` now stand for a line feed as well, a pattern no longer matches a
  value that has one more line feed at its end, and the empty pattern matches the empty string, all
  as on the SQL adapters. Escape text that a user typed before it goes into a pattern, with
  `LikePattern.Escape` or `escapeLike`: otherwise a typed backslash, `%` or `_` is read as part of
  the pattern. The SqlClient adapter refuses a pattern with a wildcard that it cannot send within
  the 4,000 UTF-16 code units that SQL Server allows for a `LIKE` pattern, the backslashes that it
  writes included, with an `ArgumentException`. Whether `a` matches `A` still depends on the
  adapter (#405, #587).

### Fixed

- The Local workspace adapter releases its database transaction after Pull, Push and Invoke, and
  Sync selects the roles of the connection's workspace only (#44, #45, #46, #259).
- Loading a population in the Memory, SqlClient and Npgsql adapters keeps a unit value that
  precedes a self-closing relation element; the loaders replaced it with an empty value (#306).
- Loading a population reports every relation of a relation type that the meta population no
  longer knows; the reporters stepped into the next relation, so the Memory adapter failed such a
  load and the SQL adapters reported every second relation only (#308).
- After a load, the Memory and Snapshot adapters initialize the database services again, so that
  the services read the loaded objects. The services kept what they had read while the population
  was still empty: with Core's services the loaded permissions were present without their metadata,
  and constructing security failed with a `KeyNotFoundException` (#323).
- Loading a population reads an object type element without objects, self-closing or with an end
  tag, as an element that holds no objects. The form with an end tag failed the load on every
  adapter, and on the SqlClient and Npgsql adapters a self-closing element made the loader skip the
  object type element that followed it directly, so its objects were not loaded (#325).
- On PostgreSQL, `Init` starts the numbering of the objects again and `Load` continues it after the
  highest loaded id, as the Memory, Snapshot and SqlClient adapters do. The Npgsql adapter left the
  sequence of the object ids where it was, so an object created after a load could get the id of a
  loaded object and fail its transaction with a duplicate key: after a load into a new database,
  and after `Init` had created the tables again for a changed schema (#326).
- On the SqlClient and Npgsql adapters a failure while a load reads or writes relations stops the
  load. The loaders rolled back the relation type that failed and went on, so the load returned
  normally without any relation of that relation type. That happened for a composite relation that
  the schema does not allow when no `RelationNotLoaded` handler is attached, for an exception
  thrown by such a handler, and for an error of the database (#329).
- Loading a population reports a value that its role type cannot hold as it is, as it reports a
  value that the unit type cannot read: a string that is longer than the size, and a decimal that
  the precision and the scale cannot hold exactly. The adapters cut, rounded or kept such a value,
  or the database failed the load (#330).
- Setting a decimal on a role gives the same result on every adapter: a decimal that the precision
  and the scale of its role type cannot hold exactly is refused with an `ArgumentException`, and
  none is rounded. The Memory and Snapshot adapters kept the decimal as it was set; the SqlClient
  and Npgsql adapters rounded it to the scale at the commit, and failed the commit for a decimal
  that was too large (#331, #349).
- Loading a population on the SqlClient and Npgsql adapters stops at an element that the loader
  does not know, as it does on the Memory and Snapshot adapters, with the same error:
  `Unknown child element <…> in parent element <…>`. The SQL loaders skipped such an element with
  everything in it and returned normally, so a file with `objects`, `relations`, a `database`
  element, an object type, a relation type or a relation under another name or in another place
  loaded as an empty database, or without those objects or relations. A self-closing element under
  an unknown name among the relation types, which every adapter skipped, stops the load too (#335).
- Loading a file without a `population` element fails with an `ArgumentException`. Every adapter
  returned normally and left an empty database, for `<allors/>` as for any other XML document. A
  population without content still loads as a population without objects (#336).
- Loading a population refuses an object with an id of 0 or below, with an `ArgumentException`: the
  id of a database object is 1 or higher. Every adapter loaded such an object, under an id that the
  platform reads as no object or as a workspace object that is not saved yet (#337).
- Loading a population stops at a relation of an object that the file does not hold, as its
  association or as a role, with an `ArgumentException` that names the relation type and the
  objects. With a `RelationNotLoaded` handler attached every adapter reported such a relation and
  went on, as if a schema change explained it, and a file with its relations before its objects
  loaded without any relation. A relation that a schema change explains is still reported, but only
  when the file holds all its objects; a role that is not a number in such a relation stops the
  load, where it was reported with its text. A handler can no longer let a relation of a missing
  object pass: such a file has to be repaired before it loads (#338).
- `Save` on SQL Server and PostgreSQL wrote a relation to an object that another transaction had
  deleted, and a load refuses such a file. `Save` now leaves out a composite relation whose
  association or role is not among the objects that it writes (#343).
- The `save` command of Core finds its file as `load` does: the `-f` option, then the
  `populationFile` setting, then `population.xml`. The option had the default `population.xml`, so
  that with the setting a `save` without `-f` wrote `population.xml` in the working directory,
  another file than the one that a `load` without `-f` reads. The new `Commands.Tests` project in
  the Core database test suite covers it (#345).
- A unit value that the four adapters do not hold alike is refused on every adapter: a float that is
  NaN or an infinity, a string with the character U+0000 or with a lone surrogate, and a binary that
  is longer than the size of its role type. Setting a role to one throws an `ArgumentException`, and
  loading a population reports such a float, a string with U+0000 and such a binary as it reports a
  value that its role type cannot hold. Every adapter accepted these values when a role was set. The
  Memory and Snapshot adapters held them, and saved U+FFFD in the place of a lone surrogate. On SQL
  Server the commit failed for the float, stored U+FFFD in the place of a lone surrogate and kept
  the bytes of the binary up to the size without an error; a load stopped at the float and loaded
  the binary cut to the size without a report. On PostgreSQL the commit failed for both strings,
  and a load stopped at the string with U+0000 (#347).
- A date and a decimal that a role returns have one form on every adapter, whenever they are read.
  Every date has the kind `Utc`: `DateTime.MinValue` and `DateTime.MaxValue` kept the kind in which
  they were set, and the SqlClient and Npgsql adapters returned them with the kind `Unspecified`
  once they came from the database. A decimal has the decimals of the scale of its role type, so
  that 1.5 is 1.50 at the scale 2: the Memory and Snapshot adapters kept the decimals with which it
  was set or loaded, in a saved file as well, and the SqlClient and Npgsql adapters did so until the
  commit. A zero has no sign: a negative zero, such as -0.004 rounded to two decimals, stayed a
  negative zero on the Memory and Snapshot adapters, and on the SqlClient and Npgsql adapters until
  the commit (#350).
- The validation of a meta population refuses a decimal role type outside a precision from 1 to 28
  and a scale from 0 to its precision, with an error that names the role type and states the rule,
  so that the generators fail on such a model and no database starts with it. Nothing checked a
  precision or a scale: SQL Server cannot create the column for a scale below zero, for a scale
  above the precision or for a precision above 38, and neither server for a precision of 0; at a
  scale above 28 the Npgsql adapter could not read the decimal that it had stored; and at a
  precision above 28 the SqlClient and Npgsql adapters stored a decimal for whose decimals `decimal`
  has no room, and then failed to read it and to save the population. The exception of
  `ObjectFactory` for a meta population that is not valid has the errors of the validation as its
  message, which was the name of the class `ValidationLog` (#351).
- Loading a population reads a value only from the text that a save writes for it, and reports any
  other text as it reports a value that the unit type cannot read. The adapters read what
  `XmlConvert`, `Guid.Parse` and `Convert.FromBase64String` take as well: white space around a value
  and in base64; a plus sign and zeros before the digits of a number; `1` and `0` as a boolean; a
  date without a zone or with an offset, and a day, a time, a month or a year as a date, so that the
  integer `2000` loaded as 1 January 2000 and a time as that time on the day of the load; a GUID in
  upper case, without hyphens or in braces, and one with a sign in place of a digit as another GUID;
  a decimal with more than 28 decimals, rounded; and in a string bytes that are not UTF-8, as
  U+FFFD. A float is read by the form of its text, so that a file with the digits that the .NET
  Framework wrote for a float still loads. A date with a fraction of a second beyond milliseconds is
  loaded cut to milliseconds, unless it is the largest date: every adapter returned it cut to
  milliseconds, and a later save wrote it cut to milliseconds on the Memory and Snapshot adapters,
  cut to microseconds on the Npgsql adapter and as it was on the SqlClient adapter (#439).
  `Serialization.ReadString` refuses a text that no save writes with a `FormatException` (#352).
- `Save` writes the same file for one population on every adapter: the file of the population as its
  roles return it. The Memory and Snapshot adapters wrote the id of an object type and of a relation
  type without hyphens, where the SqlClient and Npgsql adapters write it with hyphens, and the
  Memory adapter wrote the roles of a to-many relation in the order of its collection, which
  followed the order in which they were added and removed and, after a load, the order of the file.
  Both now write the ids with hyphens, and the Memory adapter writes the roles ascending by id. The
  SqlClient and Npgsql adapters wrote a date as the database holds it, also a date with a fraction
  of a second beyond milliseconds, which a role does not write. They now write a date as a role
  returns it, cut to milliseconds unless it is the largest date. A load reads the earlier forms as
  before (#353).
- Setting a unique role or a binary role to a unit of another type is refused with a message that
  names the unit: `RoleType is not a Unique.` and `RoleType is not a Binary.` Both said
  `RoleType is not a Boolean.` (#358).
- A load that fails leaves a database as `Init` leaves it, on every adapter: without objects, and
  with the first id for a new object. The Memory adapter kept what it had loaded before the failure,
  uncommitted in its one transaction, so that a later commit committed it and a save wrote it. The
  Memory and Snapshot adapters gave the next new object the id after the highest id that the failed
  load had read (#362).
- When a load fails on the SqlClient and Npgsql adapters, its exception reaches the caller with the
  stack trace of where it was thrown. The adapters rethrew it after they had initialized the
  database again, and the stack trace then started at `Database.Load` (#363).
- When the stream of a save fails on the SqlClient and Npgsql adapters, the caller gets the
  exception of the stream, as on the Memory and Snapshot adapters. The SQL adapters gave
  `InvalidOperationException: The Writer is closed or in error state.` in its place: their relation
  writers wrote an end element to the writer that had just failed (#364).
- A transaction on the SqlClient and Npgsql adapters keeps the command that sets a unit role, as it
  keeps its other commands. It created that command again for every flush that set the role (#370).
- On the SqlClient and Npgsql adapters the prefetch of a to-one association with a nested policy
  returns when its transaction already knows that an object has no such association: from a read,
  from the removal of the role or, for a one-to-many relation type, from an earlier prefetch of the
  association. It threw a `NullReferenceException`, for a one-to-one or one-to-many relation type
  that the adapters keep in a column of a class table (#372, #374).
- On the SqlClient and Npgsql adapters a prefetch uses what its transaction already knows of a
  to-many association, and of a to-one association of a relation type that the adapters keep in a
  relation table. It applies a nested policy to such an association when the transaction knows it,
  and it does not fetch a to-many association again that the transaction knows for every object of
  the prefetch. The policy was applied only to an association that the prefetch fetched, so that
  reading a role that the policy names still went to the database, and a to-many association was
  fetched at every prefetch (#375).
- On the SqlClient and Npgsql adapters the prefetch of a composite role with a rule without a nested
  policy loads the references of the role objects in one command, also for a role that the cache of
  the database already holds. For such a role it loaded none, so that a transaction that did not
  hold the role objects yet sent a command at the read of the role of each object (#376, #377).
- The Memory adapter's extent sort treats two objects without a value for a sort order as equal
  and lets the next sort order decide; the comparer contradicted itself, so short lists kept an
  arbitrary order and longer ones could fail the sort (#309).
- Initializing a database again in the same process forgets the objects of the previous
  population: Core's database services kept their caches of unique ids, classes, permissions,
  security and versioned ids across `Init`, `Load` and `Restore`. On PostgreSQL, where the object
  ids continued after `Init` until #326, the second `Test/Setup` of the Core test server failed;
  the Snapshot adapter and SQL Server reuse the ids, which hid the stale entries (#319).
- The System adapter fixes released on `v3.1` in June 2026 (#29, #32 to #36, #38, #39, #41 to #43,
  #47 to #49): the `Union` of ranges keeps an element equal to `default(T)`; the Memory adapter's
  `Like` follows SQL semantics and escapes metacharacters, and the SQL Server adapter's `Like`
  follows ANSI semantics with `[` as a literal; a one2one change set reports the displaced
  association; `NotAssociationContainedInEnumerable` emits balanced parentheses; `Instantiate`
  tolerates duplicate object ids; prefetching uses an object's modified composites role; a converted
  `Extent.CopyTo` honours the destination index; `Load` honours the configured schema name; the
  shared `Database` lazy caches are thread-safe; `CreateObjects` holds object ids as `bigint`;
  `ContainedIn` by objects round-trips over JSON; the Remote adapter's `GetValue<T>` converts pulled
  JSON values; and `SetCompositeRoleMany2One` detaches the previous role.
- The decimal values that `PullResponseBuilder.AddValue` adds to a pull response travel as the
  protocol's invariant strings, like decimal roles, so the Remote adapter's `GetValue<decimal>`
  keeps their precision on both JSON libraries; untyped consumers of a pull response receive
  strings for decimal values.
- The Core server's default SQL Server connection string disables the connect timeout, as the
  command and test configurations already did.
- The Core fixes released on `v3.1` in June 2026 (#50 to #57, #61 to #64): a nested prefetch policy
  is built on the nested builder; the resource `Merger` preserves the structure of a duplicate key's
  data element and gets its own test project, `Merge.Tests`, in the Core database test suite;
  `commands.sh` quotes the arguments it forwards; the UML template renders a many-valued role as an
  array; a pull dependency with an unknown or mismatched meta tag is logged and ignored instead of
  failing the pull; `Invoke` and `Push` are no longer retried on a database exception, since a
  retry after an ambiguous commit would apply the unit twice, while `Pull` and `Sync` still are; the
  test share holders controller resolves the current user through `IUserService`; and the Core test
  suites drop a denied-permissions stub, a `SelectRef` stub and a vacuous sign-out test, and run the
  push test of a workspace object without a workspace.
- The TypeScript workspace fixes released on `v3.1` in June 2026 (#84, #85): `nodeLeafs` returns the
  leaf nodes of a tree, covered by the new `system-workspace-domain-tests` project in the TypeScript
  workspace suite, and an object's `toJSON` serializes it through its strategy. The pull retry is
  covered by the regression test of #276, which fails a pull's first SQL command.
- The fixes of the archived line of `main` from August and September 2026 (#270 to #272, and the
  platform part of #261): the .NET workspace sorts the collection a composites role is set from, so
  lookups in the role no longer miss objects given in creation order; `ITransaction.Instantiate(IObject)`
  returns null for null in the SQL adapters, as it does in the memory adapter; the generated lazy meta
  of the .NET workspace compiles for a workspace without inheritance, covered by the new
  `Generate.Tests` project in the Core database test suite, which generates and compiles the
  workspace meta of every workspace of the test domain; `AllorsUserStore.CreateAsync` no longer fails
  for a user created with a password hash, the store logs the exceptions it turns into failed
  results, and the generated builder guard spells its message "One multiplicity".
- The workspace fixes of the archived line of `main` from June and October 2026 (#87, #89, #90, #92
  and #282), with its corrections of two tests (#93, #94), and two fixes that complete them. In the
  TypeScript workspace, removing an object from a composites role with `Origin.Session`, or an item
  from such a one-to-many role, removes it instead of adding it, and adding an item to such a
  one-to-many role records the association as the item's association instead of the item itself.
  After a checkpoint of the session, which `reset` also takes, a role or association with
  `Origin.Session` that becomes empty is empty instead of keeping its value at the checkpoint. A
  `Binary` unit from a pull keeps the base64 value that the server sent instead of being encoded a
  second time. A pull compares the unit values of a locally edited object by value, the contents of
  a .NET binary and the time of a TypeScript date, so an unchanged value that arrives as a new
  instance no longer counts as a remote change that refuses the merge; a change between
  `DateTime.MaxValue` and the last millisecond of the year 9999, which a JavaScript date cannot tell
  apart, still refuses it. The test `pushShouldUpdateId` now asserts the id before and after the
  push, `deniedPermissions` fails when the pull returns no denied object, and
  `knownRevocationIsNotRequestedAgain` checks that a role with `Origin.Session` stays readable and
  writable next to a revoked write.
- In the TypeScript workspace, setting a many-to-one role with `Origin.Session` to another object
  takes the association out of the associations of the previous role. The previous role kept it:
  `SessionOriginState.setCompositeRoleMany2One` removed the association from the associations of
  the new role, which did not hold it yet (#440).
- `AllorsUserStore.HasPasswordAsync` answers whether the user has a password hash, a fix from the
  security hardening of the archived line of `main` (#255). It returned the inverse, so the account
  pages of ASP.NET Core Identity sent a user with a password to "set password" and a user without
  one to "change password".
- The Npgsql adapter fixes of #80, released on `v3.1` in June 2026. The adapter sets
  `Npgsql.EnableLegacyTimestampBehavior` itself, in a module initializer; only the fixture of its
  tests set it. The adapter connects to the lower-cased database name, the name PostgreSQL gives a
  database created without quotes, so `Database=AllorsCore` reaches `allorscore`; a database created
  under a quoted name with capitals has to be renamed.
- The PostgreSQL adapter tests pool their connections, a fix of the archived line of `main` from
  September 2026 (#273). Their connection string set `Pooling=false`, so every transaction opened
  and closed a connection, and every close left a port in `TIME_WAIT`. Against a PostgreSQL in a
  local container, whose port forwarder holds a second port per connection, the suite in parallel
  used up the ephemeral ports of the host within seconds (`Can't assign requested address`). It now
  passes in parallel.
- `Init` of the SqlClient and Npgsql adapters no longer keeps a refusal. A database object that
  was refused a transaction, because its schema was missing or invalid, stayed refused after
  `Init` had built the schema. It now validates the schema again and opens the transaction
  (#388).
- `Init` of the SqlClient adapter switches snapshot isolation on whatever the name of the
  database. Its statement named the database, without brackets and inside a string literal, so it
  did not compile for a name that needs brackets or that holds a quote or a bracket, such as
  `allors-core`, and `Init` failed on a database with such a name. `Init` now alters the database
  of its connection, `ALTER DATABASE CURRENT` (#393).
- The SqlClient adapter refuses further statements and `Commit()` when the driver reports a
  failure while executing a command or reading its rows or column values. It also refuses them
  when SQL Server has ended the database transaction. Both throw `TransactionFailedException`,
  a new `DbException` in `Allors.Database.Adapters.Sql.SqlClient`, until `Rollback()` is called.
  Its inner exception is the first failure the driver reported for that transaction, if any.
  Previously, writes after an update conflict could commit immediately, and a commit after a
  command timeout could omit the changes that timed out. Roll back and redo the work after a
  reported failure. If the driver suppresses an error when a reader closes and SQL Server
  keeps the transaction open, the transaction can still commit. PostgreSQL already refuses
  further statements after a server-side statement error (#414).
- On the SqlClient and Npgsql adapters two unit roles of one object whose full names differ only in
  case, such as `Work.FlowOwner` and `Workflow.Owner` of a class that implements both interfaces,
  each keep their own value. When both were set before one flush, both columns received the value
  of one of them, without an error: the adapters named the parameter of a unit role after the full
  name of the role, and the statement that sets several unit roles of an object took the parameter
  of the one for the other. The parameter now carries the id of the relation type (#422, #423).
- The statement of an extent on the SqlClient and Npgsql adapters hands out the aliases of its
  joins itself, as it does for its tables. The alias of a join was the full name of its role or of
  its association with a suffix, and an extent failed when the server took two of them for one
  name. A filter with two roles whose full names differ only in case failed with `42712` on
  PostgreSQL and with error 1011 on a SQL Server database whose collation ignores case. PostgreSQL
  keeps 63 bytes of an alias: there `AddInstanceof` failed with `42712` for a role with a full name
  of 61 characters or more whose relation has a table of its own, and for the association of such
  a role (#418, #422, #423).
- On the SqlClient and Npgsql adapters `AddContains` gives the table in its `EXISTS` an alias of its
  own. A table with the name of an alias of the statement, such as the table `alias2` of a class
  `Alias2`, was read in the place of the extent that had that alias, and the filter matched no
  object, without an error (#423).
- On the SqlClient and Npgsql adapters `AddContainedIn` on a role that holds one object, and that
  the adapters keep in a column of a class table, writes that column with the alias of its table.
  Next to a filter that joins the same table again, such as `AddExists` on a one-to-many role of a
  class to itself, the server refused the statement, with `42702` on PostgreSQL and with an
  ambiguous column name on SQL Server (#428, #474).
- On the SqlClient and Npgsql adapters a database object no longer keeps a refusal of its schema.
  It kept the result of its first validation, so one that was refused a transaction stayed refused
  after another database object, of another process for example, had built the schema, until its
  process restarted. While the schema is missing or invalid, every transaction and every
  `EnsureIndexes()` now validates it again, as a transaction already reads the indexes again while
  one is missing. A refusal reports what its own validation found, also when another caller has
  validated the repaired schema in the meantime. A valid schema is validated once, as before
  (#477).
- On the SqlClient and Npgsql adapters `Init` drops and creates the tables in one transaction when
  it builds the schema again, on SQL Server together with the table types. An `Init` that failed
  while it built the schema, for example at a view that has the name of a table of the model, had
  by then dropped every table of the adapter and created some of them again, empty. Such an `Init`
  now changes nothing: the tables and their rows are as they were. On PostgreSQL `Init` creates its
  indexes in that transaction as well, and the transaction holds a lock on each table, index and
  sequence that it drops and creates until it commits, 1,697 locks for a model of 132 tables. When
  the lock table of the server cannot hold them, `Init` fails and changes nothing: its message has
  the `53200` of the server and the server's hint to raise `max_locks_per_transaction` (#472,
  #476).
- On the SqlClient and Npgsql adapters a change set holds the change of a role or an association
  that holds several objects when one object was added, removed and added again since the previous
  checkpoint, or removed, added and removed again. The adapters kept the objects that were added
  and the objects that were removed, and reported no change when the two sets were equal, as they
  are after such a sequence. The object with the role was missing from `Associations` for a
  one-to-many and a many-to-many role, and the object in the role from `Roles` for a many-to-many
  and a many-to-one role, so a derivation did not match the change against the patterns of its
  rules. After a subject of a `Grant` was removed, added and removed again in one derivation,
  `GrantEffectiveUsersRule` did not run, and the effective users of the `Grant` still held that
  user (#401, #479).
- The first calls of the methods of a class can come from several threads at once. `MethodCompiler`
  kept the compiled parts of the interfaces of a class in a `Dictionary` that those calls wrote
  without a lock. A call could fail with an `InvalidOperationException` from that `Dictionary`, and
  a method could then fail on every later call until the process ended, most likely when a new
  server process takes its first requests (#429, #484).
- On the SqlClient adapter `AddContainedIn` with an `IEnumerable<IObject>` sends the ids of the
  objects as one table-valued parameter, of the table type for objects that `Init` already creates,
  where it wrote every id into the statement. SQL Server took longer as the list grew, most of all
  for a negated filter, and could not produce a query plan for a list of 99,999 objects. The text
  of the statement no longer changes with the list, and an extent over an interface sends the list
  once for all its classes (#503, #523).
- On the SqlClient and Npgsql adapters `AddNot().AddContainedIn` with an `IEnumerable<IObject>`, on
  a one-to-many role or on the association of a many-to-one role that the adapters keep in a column
  of a class table, leaves out an object when one of its related objects is in the list. The
  adapters tested each related object on its own and returned such an object when another of its
  related objects was not in the list (#523).
- The Memory and Snapshot adapters evaluate an extent again after an evaluation that threw. When its
  filter threw, an extent kept the objects that it had found until then as its result, and the next
  use of the extent answered with those. When its sort threw, the next use answered with the objects
  in the order that the sort had left, also for a union, an intersection or a difference (#512,
  #524).
- On every database adapter, `AddSort` throws an `ArgumentException` if the extent's type lacks
  the role type. The message names the extent type and the role type. Predicates on an unrelated
  role type already threw an `ArgumentException`. Previously, Memory and Snapshot treated objects
  without the role as having no value for the sort. An extent of an interface could therefore
  sort by a role specific to one of its classes. SqlClient and Npgsql used the role's column in
  the query, so the sort could succeed when every queried class table had that column. If a
  queried table lacked the column, SQL Server reported `Invalid column name` on the first read.
  SqlClient then refused further SQL statements in that transaction until rollback.
  `AddSort` also throws an `ArgumentNullException` for a missing role type. Previously a read
  could fail when it reached that sort. Memory and Snapshot could read an extent with zero or one
  result without comparing any objects. Both checks run before `AddSort` changes the extent.
  For a pull with either sort, the Local workspace adapter throws the same exception as
  `AddSort`. The JSON API returns HTTP 500, and the Remote workspace adapter throws an
  `HttpRequestException` (#548).
- On the SqlClient and Npgsql adapters `AddContains` under `AddNot`, along the association of a
  many-to-one role, leaves out exactly the objects whose association holds the given object. The
  adapters tested each object of the association on its own: they left out the objects whose
  association was empty, and returned an object when another object of its association was not the
  one given. Under `AddNot`, inside an `AddAnd` or an `AddOr`, `AddContainedIn` with an
  `IEnumerable<IObject>` tests whether any related object is in the list. This applies along a
  one-to-many or a many-to-many role and along the association of a many-to-one or a many-to-many
  role. The surrounding predicates combine and negate that answer. Previously, a second related
  object outside the list could change the result. Directly under `AddNot`, the adapters already
  tested the list correctly. Through a pull, the wrong answers told whether an object was related
  to objects that the pull leaves out or whose role the user may not read. In
  `Allors.Database.Data`, an `Equals` without a role type or an association type compares with the
  object whose id the argument of its `Parameter` holds. It compared with its `Object`
  instead, so when only its `Parameter` named an object, it matched no object on the Memory and
  Snapshot adapters and threw an `ArgumentNullException` on the SqlClient and Npgsql adapters
  (GHSA-x5g2-qgqw-f729, #565).
- On the SqlClient and Npgsql adapters the trace events of a prefetch of a composite role or of an
  association can be formatted when the prefetch rule has no nested policy. `ToString` of such an
  event threw a `NullReferenceException`, and so did `ToString` of its `SinkNode` (#519, #579).
- A .NET workspace session keeps the members of a collection after a push gave one of them its
  database id. The session keeps such a member at its place in the collection, and the adapters
  read the ids of the collection as if they were in order. The Remote adapter removed a member
  from the database when the collection was assigned again or when that member was added a second
  time. On both adapters the session did not find the member any more: removing it did nothing,
  adding it again put it in the collection twice, and the member did not find the object that
  holds it. Assigning the same members counted as a change (#513, #593).
- In a .NET workspace session a reset takes a changed object of the database out of the next
  push, through `IStrategy.Reset()` and through `ISession.Reset()`, also when a handler of
  `ISession.OnChange` resets the object. The object stayed listed for that push. The push then had
  a version error when another transaction had changed the object in the meantime; otherwise the
  Remote adapter sent the object without roles, which the server answers with HTTP 500 (#514,
  #467, #593).
- A .NET workspace session takes just the moved object out of the collection that held it when a
  member of a one-to-many role is added or assigned to another object. It emptied that
  collection, and the push removed its other members from the database, including members that
  the session had not pulled. An assignment emptied the receiving collection instead. The session
  now reads the collection that held the object, so the move throws an `Exception` with the
  message `Strategy is not in Session.` when that collection holds an object that is not in the
  session (#594, #593).
- A TypeScript workspace session finds a member of a collection after a push gave that member its
  database id. The session keeps such a member at its place in the collection, but it read the
  collection from its record in the order of the database ids and searched it as if it were in its
  own order. Adding the member again put it in the collection twice, removing it did nothing,
  assigning the same members counted as a change, and `session.checkpoint()` reported members
  that had not changed. The database lost no member, because the JSON adapter sorts the ids that
  it pushes. A session now lists a collection in one order, in which a member that it created
  comes first, also after the push and the pull that follow (#596, #611).
- A TypeScript workspace session takes just the moved object out of the collection that held it
  when a member of a one-to-many role is added or assigned to another object. An add emptied that
  collection, and the push removed its other members from the database. An assignment left the
  object in the collection that held it until the next pull. The session now reads the collection
  that held the object before it changes anything, so the move throws an `Error` with the message
  `Object is not present in session.` and leaves no change pending when that collection holds an
  object that was never pulled. Before, such an add threw after it had changed the receiving
  collection, and such an assignment did not throw (#595, #611).
- `strategy.diff()` of a TypeScript workspace session returns an empty `changedRoles` for a
  collection that a pending change leaves empty. It threw a `TypeError` after the last member of
  a collection was removed, after an add moved that member to another object, after `null` was
  assigned to the collection, and for a new object whose only member was added and removed again
  (#611).
- `ISession.Checkpoint()` of a .NET workspace session reports the roles that a pull changed, on
  the Local and the Remote adapters. A checkpoint visited an object only when the session had
  edited it since the previous checkpoint. Its change set now holds a role to which a pull brought
  another value, also on an object without a pending edit and on the first pull after the session
  created and pushed the object. On the Local adapter it holds a role that became readable or
  unreadable while the version of its object stayed the same. The change set leaves out a pending
  edit of a role that the user may not read, which the session shows as empty. The session raises
  `ISession.OnChange` once for each object that a pull changes in one of these ways; such a pull
  raised no event before. The session raises these events, and those for the objects that a pull
  adds to the session, after it has applied the whole pull, so a handler can read every object of
  that pull and take a checkpoint. The events for added objects came while the pull was being
  applied, when the session did not yet hold every object of that pull (#500, #515, #598).
- `ISession.Checkpoint()` of a .NET workspace session no longer throws an `InvalidCastException`
  after a pull merged a new version of an object that has a pending edit of a role that holds one
  object or several, on the Local and the Remote adapters (#500, #598).
- `session.checkpoint()` of a TypeScript workspace session reports the roles that a pull changed.
  A checkpoint visited an object only when the session had edited it since the previous
  checkpoint. Its change set now holds a role to which a pull brought another value, also on an
  object without a pending edit and on the first pull after the session created and pushed the
  object. Where the record of a visited object had another version than at the previous
  checkpoint, the checkpoint compared the ids of the record with the objects of a pending edit.
  For an edit of a role that holds objects, its change set held the objects that the role held
  before and not the object that the edit added or set. After a checkpoint had seen such an edit
  and a push and a pull had followed, the first checkpoint after the next edit of the object held
  a number next to the object for a role that holds one object, and threw a `TypeError` for a
  role that holds several. Such a checkpoint also reported every date of the object, because each
  record holds a `Date` of its own for the same instant. A checkpoint no longer reports a unit
  role that had no value and to which `null` was assigned. `session.reset()` resets the objects
  in the change set of a checkpoint that it takes, so it now also resets the objects that a pull
  changed and discards an edit of such an object that an earlier checkpoint had reported. That
  edit stayed pending before (#612, #615).
- `ISession.Reset()` of a .NET workspace session discards every pending edit of a database role,
  on the changed objects of the database and on the objects that the session created. It reset
  the objects in the change set of its own checkpoint, so an edit stayed pending when an
  `ISession.Checkpoint()` came between the edit and the reset, and when the edit repeated one that
  an earlier reset had discarded: the role kept the edited value, `HasChanges` stayed true and the
  next push sent the edit. A session reset now leaves an object that was pushed and not yet
  pulled as it is. The object keeps the pushed values until the pull.
  When such an object was in that change set, the reset made it show its values from before the
  push (#597, #598).
- `ISession.Reset()` of a .NET workspace session takes no checkpoint. The next
  `ISession.Checkpoint()` therefore still reports what the session collected before the reset,
  such as an object that it created. Before, the reset took a checkpoint of its own and that
  change set was lost (#603, #598).
- After a successful push a .NET workspace session has no pending edit for the pushed objects, on
  the Local and the Remote adapters. The objects show the pushed values until the pull, as before,
  and `CanWrite…` stays false until then. Those values no longer count as edits:
  `ISession.HasChanges` and `IStrategy.HasChanges` are false, `IStrategy.Diff()` is empty and
  `IStrategy.HasChanged` is false for a pushed role, and `IStrategy.Reset()` and
  `IStrategy.RestoreRole` leave a pushed object as it is. The session kept the pushed values among
  its pending edits until the pull. `HasChanges` stayed true and `Diff()` reported the pushed
  values, so an application could not tell from them whether an edit still waited for a push, and
  `IStrategy.Reset()` and `RestoreRole` made the object show its values from before the push,
  which the database no longer held (#602, #608).
- The .NET Remote workspace adapter keeps an edit that the application makes while a push awaits
  its response. The push stores what the session held when it built the request. An edit made
  after that stays a pending edit on top of the pushed value, and an object created meanwhile
  waits for the next push, which needs a pull first. A successful response took every edit of a
  pushed object for a pushed value, so the next pull replaced the later edit by the value that
  was sent. It also emptied the queue of new objects, so no later push sent an object created
  meanwhile (#608).
- `IStrategy.RestoreRole` of the only edit of an object resets the object in a .NET workspace
  session, on the Local and the Remote adapters: `HasChanges` is false for it, and an object of
  the database leaves the next push. The object kept an empty set of edits, so
  `IStrategy.HasChanges` and `ISession.HasChanges` stayed true and the object stayed queued for
  the next push. On the Remote adapter that push sent the object without roles, which the server
  answered with HTTP 500 (#608).
- On the Local workspace adapter a role that holds one object can be cleared when the user may
  write but not read it. `Remove…` did nothing, because the record leaves such a role out and the
  session took it for empty. When another transaction changes an object while the session has a
  pending edit of a role that the user may not read, the pull reports the object in `MergeErrors`
  and the session keeps the version it had. It merged the new version, so the next push could
  overwrite a change that the user did not see (#500, #598).

### Security

- A failed sign-in counts towards Identity's lockout, so repeated wrong passwords lock the account
  for the configured period (#58).
- An Identity update is rejected when the user's security stamp changed since the user was loaded,
  so recording a failed sign-in cannot undo an intervening password change.
- A production error response carries a generic message instead of the exception's message; the
  development environment keeps the message and the stack trace (#60).
- The JSON API requires a signed-in user. A request to `access`, `invoke`, `permission`, `pull`,
  `push` or `sync` without a valid bearer token receives HTTP 401, where a missing or expired token
  ended in HTTP 500 before. The sign-in endpoint stays open (#434).
- `AddAllorsJwtBearer`, which the Core test server and the sample server call after
  `AddAllorsStores`, validates a bearer token with the settings with which the sign-in endpoint
  signs it: the UTF-8 bytes of `JwtToken:Key`, the issuer of `JwtToken:Issuer`, and the audience of
  `JwtToken:Audience` or, without it, the issuer, each when it has a value. The Core test server
  validated with the ASCII bytes of the key and checked neither the issuer nor the audience. A
  server stops at startup when the key has fewer than 32 UTF-8 bytes, the minimum for HS256 (#434).
- A user that is built without a value for `UserLockoutEnabled` gets lockout enabled, so the lockout
  of a failed sign-in also applies to the users that an application builds itself. Before, it
  applied only to users that Identity created or whose role was set (#434).
- `System.Text.Json` moves from 10.0.11 to 10.0.16, and `Microsoft.Extensions.Identity.Core` and
  `Microsoft.AspNetCore.Identity.UI` move from 10.0.7 to 10.0.16. Servers running .NET 10 also
  need the .NET and ASP.NET Core runtimes at 10.0.16 or a later 10.0 patch. Rebuild and redeploy
  self-contained applications with the patched runtime (#561, #564).
  - Before the update, JSON validation could consume excessive CPU and caching JSON property names
    could exhaust memory. Both issues can occur before sign-in.
    [CVE-2026-128145](https://github.com/dotnet/announcements/issues/527),
    [CVE-2026-136570](https://github.com/dotnet/announcements/issues/537).
  - Identity fixes excessive CPU use during Unicode normalization. Core's password sign-in uses
    Identity to normalize the user name before checking the password. Identity also fixes excessive
    resource use during passkey attestation and assertion by a signed-in user in applications that
    enable passkeys. [CVE-2026-133289](https://github.com/dotnet/announcements/issues/550),
    [CVE-2026-136581](https://github.com/dotnet/announcements/issues/547).
- A pull by id or extent through the JSON API or the Local workspace adapter checks what the user
  may read. Whether the user may read a role depends on the access control list of the
  object that holds it, the list that a sync uses as well: for a role, the object whose role the
  pull reads or follows, and for an association, each object at its other end. An extent answers
  only with the objects on which the user may read every role that its predicates, their paths and
  its sorts use, before it pages, and a nested extent or a predicate along an association counts
  only the objects on which the user may read the roles that it uses. A select, an include and a
  dependency follow a role or an association only where the user may read it, and a pull starts
  from, passes through and counts in its predicates no object of a class outside the workspace.
  Before, which objects a pull returned, and in which order, answered questions
  about roles that the user may not read, also about roles in no workspace, such as a user's
  password hash, and a select, an include or a dependency could follow a relation that the user may
  not read. When predicates or sorts require read permission on the objects of an extent, the pull
  prefetches security for all the objects it finds. It checks their permissions as it reads them,
  so a bounded page can fill before it checks every object. A nested extent and an `Exists`,
  `InstanceOf` or `ContainedIn` along an association build lists of objects before the outer
  extent runs, and so do an `Exists` and an `InstanceOf` along a role whose type has a class outside
  the workspace, with every object that the role holds. An `Equals` or `Contains` along an
  association checks the named object directly (GHSA-x5g2-qgqw-f729, #565).

### Removed

- Base and Apps: the domains `dotnet/Base` and `dotnet/Apps`, the Angular applications and
  libraries under `typescript/modules/apps` and `typescript/modules/libs`, the end-to-end tests
  under `typescript/e2e`, the Angular workspace script, their configuration templates, build
  targets, solution folders and CI jobs, and the Angular toolchain of the TypeScript workspace.
  Base and Apps continue on the `v3.1` branch.
- The isolation level setting of the SQL adapters: `Configuration.IsolationLevel`,
  `Database.IsolationLevel` and `Database.DefaultIsolationLevel` of `Allors.Database.Adapters.Sql`,
  the `isolationLevel` argument of `DatabaseBuilder` and the `-i` option of the Core commands. The
  SQL Server and PostgreSQL adapters begin every transaction at the isolation level Snapshot, which
  was the default (#342).
- The stored procedures of the SqlClient adapter, and its table types `_ti_…`, which nothing used.
  `Init` creates the tables, their indexes and the table types that the statements of the adapter
  use, and a transaction no longer compares the procedures of a schema with those of the mapping.
  With them go `SchemaProcedure`, `Schema.ProcedureByName`, `Schema.GetProcedure`,
  `Validation.MissingProcedureNames`, `Validation.InvalidProcedures`,
  `Mapping.ProcedureDefinitionByName` and `Mapping.GetTableTypeNameForIn` of
  `Allors.Database.Adapters.Sql.SqlClient`. A database that is initialized after this change holds
  no procedures, so an earlier version does not accept it. A database that was initialized before
  this change keeps its procedures and the table types that they use, and `Init` leaves them: it
  drops only the table types whose names start with `allors_t_` (#470), which no procedure of an
  earlier version uses. Drop and create the database between the save and the load of an upgrade,
  which `DatabaseProvisioning.DropCreate` of `Allors.Database.Builder` does, and it holds none. SQL
  Server does not drop a table type that a procedure uses: when an application procedure uses a
  table type of the adapter, an `Init` that has to recreate the schema fails with error 3732,
  `Cannot drop type … because it is being referenced by object …`, before it has touched a table.
  Save the definition and the permissions of that procedure before dropping it, then restore it
  against the new schema after `Init` (#368).
- The table type `_t_vo` of the SqlClient adapter and its class `VersionedObjectDataRecord`, which
  nothing used. A database that was initialized before this change keeps the table type, which
  nothing uses (#369).
- The functions of the Npgsql adapter. `Init` creates the tables and their indexes, and a
  transaction no longer compares the functions of a schema with those of the mapping. With them go
  `SchemaProcedure`, `Schema.ProcedureByName`, `Schema.GetProcedure`,
  `Validation.MissingProcedureNames` and `Validation.InvalidProcedures` of
  `Allors.Database.Adapters.Sql.Npgsql`, and what only the signatures of the functions used: the
  fields `ElementType`, `TypeName` and `Name` of `MappingArrayParameter`, whose constructor now
  takes the mapping and the name. A database that is initialized after this change holds no
  functions, so an earlier version does not accept it. A database that was initialized before this
  change keeps its functions, which `Init` leaves and nothing calls. Drop and create the database
  between the save and the load of an upgrade, which `DatabaseProvisioning.DropCreate` of
  `Allors.Database.Builder` does, and it holds none. The adapter no longer sets the process-wide
  switch `Npgsql.EnableStoredProcedureCompatMode`, with which Npgsql calls a function for a command
  of the type `StoredProcedure`. Such a command of an application in the same process now calls a
  procedure, as Npgsql does without the switch, and fails for a function with `42809: … is not a
  procedure` unless the application sets the switch itself (#379).
- `ICommand.CommandType` of `Allors.Database.Adapters.Sql`, and the property `CommandType` of
  `Command` in the SqlClient and Npgsql adapters. The adapters send every command as a statement,
  the type `Text` that a command of both drivers has from its creation, so they no longer set the
  member. A command that an application creates through `IConnection.CreateCommand()` is a
  statement as well and cannot be given another type (#383).
- The classes `SchemaTableType`, `SchemaTableTypeColumn` and `SchemaIndex` of
  `Allors.Database.Adapters.Sql.Npgsql`, which the adapter never instantiated, and the members that
  it never filled: `Validation.MissingTableTypeNames`, `Validation.InvalidTableTypes` and
  `Schema.IndexByIndexNameByTableName`, with `Schema.GetIndex`, which always returned null. The
  validation of a schema reports its missing and invalid tables, as before (#384).
- The index read of the SqlClient adapter, which nothing used: the validation of a schema read its
  indexes from `sys.indexes` into `Schema.IndexByIndexNameByTableName` and never looked at them.
  That query goes, with `SchemaIndex`, `Schema.IndexByIndexNameByTableName` and `Schema.GetIndex`
  of `Allors.Database.Adapters.Sql.SqlClient`. The validation of a schema reports its missing and
  invalid tables and table types, as before (#385).
- The Nuke target `Reset`, which every `Ci*` target except `CiDotnetSystemSharedTest` ran. On
  Windows it stopped by force every running `node.exe`, `chrome.exe` and `chromedriver.exe`, with
  its child processes, whichever program had started it. The `Ci*` targets run the same suites
  without it (#485).
- The implicit conversions from an array to an extent: `Extent` and `Extent<T>` of `Allors.Database`
  no longer convert from `IObject[]`. An array given to `AddContainedIn` took the `Extent` overload
  through that conversion, which the SQL adapters refused with `InvalidCastException`; it now takes
  the `IEnumerable<IObject>` overload on every adapter. On Memory and Snapshot, `AddContainedIn`
  previously copied the array when the filter was added. These adapters now read the array when
  they evaluate the filter. If you reuse the array, pass `members.ToArray()` to preserve its
  membership at the time of the call.
  `Union`, `Intersect` and `Except` refused an array operand on every adapter with
  `InvalidCastException`, and such a call no longer compiles.
  Where code assigned an array to an `Extent` or an `Extent<T>`, use the array, for example
  `(C1[])transaction.Create(m.C1, count)` or `(C1[])extent.ToArray(typeof(C1))`. The extent held a
  copy of the array: where the code changes the array afterwards, use a copy of it (#525).
- Workspace object masking. A mask named a role type for a class, and a pull and a sync left out an
  object of that class when the user could not read that role; only Core's test domain configured
  one. A pull and a sync now leave out an existing object only when its class is outside the
  workspace, which does not depend on the user and does not change while the server runs; the checks
  of #565 on roles are unchanged. `IWorkspaceMask`, `IAccessControl.HasMask`,
  `IAccessControlList.IsMasked()` and `WorkspaceAclsService.WorkspaceMask` are gone, with every
  `HasMask` and `IsMasked` of the database and the workspace access control and of their lists, and
  the constructors of `WorkspaceAclsService` and `WorkspaceAccessControl` no longer take masks. An
  application removes its `WorkspaceMask` class and its registration in `DatabaseServices`, and the
  mask argument where `TransactionServices` creates `WorkspaceAclsService`, as the sample does; one
  with its own implementation of `IAccessControl` or `IAccessControlList` removes `HasMask` and
  `IsMasked` from it. Nothing replaces a mask. An object of a class of the workspace is returned
  with its id, its version, its grants and its revocations, also when the user can read none of its
  roles, and a role that the user can read names every object that it holds whose class is in the
  workspace. An application that masked a class leaves the class out of the workspace when no user
  of that workspace may see it, or names the role in a predicate or a sort of an extent, which then
  leaves out the objects on which the user cannot read that role, as the mask did. An object that a
  pull reaches through a role, an include or a select, or that a sync names in a role, is named by
  its id: read permission on that relation is the control, and an application that hid single
  objects behind a relation that the user can read loses that. A sync of the JSON API no longer
  reads the security of the objects that its roles hold. The test domain loses `TrimFrom` and
  `TrimTo` (#449, #579).
- Named procedures. A procedure was a class of the domain that implemented `IProcedure`. A client
  named it in a pull request, and the database ran it before the pulls of that request, with the
  collections, objects and values that the request gave it, and returned the collections, objects
  and values that it added. Every signed-in user could call every procedure, and a procedure could
  change objects and commit them; only Core's test domain had procedures. `IProcedure`,
  `IProcedureContext`, `IProcedureInput`, `IProcedureOutput`, `ProcedureInput` and the service
  `IProcedures` of `Allors.Database` are gone, with Core's registry `Procedures`, the `Procedure` of
  `Allors.Database.Data`, of `Allors.Protocol.Json.Data` and of `Allors.Workspace.Data`, the
  `VisitProcedure` of their visitors, the conversions of a procedure to and from JSON, and the field
  `p` of `PullRequest`. The .NET workspace loses `ISession.CallAsync(Procedure, params Pull[])`, and
  the TypeScript workspace `session.call`, `Procedure` and `procedureToJson`, with the functions
  `collectionToJson`, `objectsToJson`, `valuesToJson` and `poolToJson` that only it used.
  `PullResponseBuilder` no longer implements the context and the output of a procedure, and loses
  `AddError`. An application removes its implementations of `IProcedure` and its registration of
  `IProcedures` in `DatabaseServices`, as the sample does. Nothing replaces a procedure as such. A
  selection of objects becomes a pull, with a prepared extent or select where its definition has to
  stay on the server. A value that follows from objects becomes a derived role. A result that the
  server computes on request becomes a method: the client invokes it, the method stores the result
  in roles, and the client pulls those. The values of a pull response are removed as well (#605).
  The server does not refuse a pull request that still names a procedure: it ignores the
  field `p`, as it ignores every field that it does not know, and answers the pulls of the request
  (#455). The test domain loses the procedures `TestUnitSamples` and `TestValues`; the Core test
  server gives a `UnitSample` its values through its endpoint `Test/UnitSample` instead
  (#453, #588).
- Custom-route pulls. A custom-route pull was a controller of an application that built the answer
  of a pull with `Api.CreatePullResponseBuilder`, and that a .NET client called by its route with
  `ISession.CallAsync(object args, string name)`. Only the Remote adapter sent such a call; the
  Local adapter threw a `NotImplementedException`, and the TypeScript workspace had no counterpart.
  Only controllers of the Core test server built such answers, and no test called them.
  `Api.CreatePullResponseBuilder` of Core is gone, with `ISession.CallAsync(object args, string
  name)` and its implementations, `Pull(object args, string name)` of the Remote adapter's
  `DatabaseConnection` and of its two JSON variants, `Execute(object args, string name)` and
  `AddValue` of the Local adapter's `Pull`, and the controllers `Organisations`, `People`,
  `PeopleSheet`, `TestEmployees`, `TestHome`, `TestNoTree`, `TestPull` and `TestShareHolders` of
  the Core test server. A client pulls through the `pull` route of the JSON API only. An
  application replaces each of its custom pull controllers: a selection becomes a pull, with a
  prepared extent or select where its definition has to stay on the server, and other logic becomes
  a method that the client invokes, or an endpoint of the application that the client follows with
  a pull. It removes its calls of `CallAsync(args, name)`, and an application with its own
  `ISession` or its own Remote `DatabaseConnection` removes the member. `PullResponseBuilder` stays
  public, without `AddValue`: #605 removes the values of a pull response, which only such a
  controller could still add (#454, #606).
- The values of a pull response: the unit values that a pull result held by name, next to its
  collections and its objects. Only a named procedure and the controller of a custom route added
  values, and both are removed (#453, #454), so no pull added a value and no workspace received
  one. `AddValue` of `PullResponseBuilder` is gone, with the field `v` of `PullResponse` in .NET
  and in TypeScript, `Values`, `GetValue(key)` and `GetValue<T>(key)` of the .NET `IPullResult`, of
  the Local adapter's `Pull` and of the Remote adapter's `PullResult`, and `values` and
  `value(name)` of the TypeScript `IPullResult`, of the typings that the template
  `workspace.domain.ts.stg` generates for it, and of the JSON adapter's `PullResult`. The
  constructor of the Remote adapter's `PullResult` loses its parameter `unitConvert`, which only
  converted a value from JSON. A pull response of the JSON API no longer has the field `v`, which
  held an empty object. The .NET Remote adapter of an earlier version therefore throws an
  `ArgumentNullException` when an application reads `Values` or calls `GetValue` on a result from
  a server with this change; the TypeScript workspace of an earlier version keeps an empty
  `values`. An application removes its reads of `Values`, `GetValue`, `values` and `value`, and its
  calls of `AddValue`, and generates its TypeScript workspace again. A value that follows from
  objects becomes a derived role, whose read permission decides who sees it. A result that the
  server computes on request becomes a method: the client invokes it, the method stores the result
  in roles, and the client pulls those (#605, #610).

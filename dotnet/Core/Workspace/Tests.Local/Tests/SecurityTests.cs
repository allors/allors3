// <copyright file="MethodTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace.Local
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using Allors;
    using Allors.Database.Domain;
    using Allors.Workspace;
    using Allors.Workspace.Data;
    using Xunit;
    using Denied = Allors.Workspace.Domain.Denied;
    using ITransaction = Allors.Database.ITransaction;

    public class SecurityTests : Workspace.SecurityTests, IClassFixture<Fixture>
    {
        public SecurityTests(Fixture fixture) : base(fixture) => this.Profile = new Profile(fixture);

        public override IProfile Profile { get; }

        [Theory]
        [InlineData("fresh connection")]
        [InlineData("cached record")]
        [InlineData("pending edit")]
        [InlineData("conflicting edit")]
        [InlineData("write-only conflicting edit")]
        public async Task ChangedRevocation(string scenario)
        {
            var conflict = scenario == "conflicting edit";
            var editBeforeRevocation = scenario == "pending edit" || conflict;

            // A second Denied object keeps the permission to read the role.
            long otherId;
            using (var transaction = ((Profile)this.Profile).DatabaseConnection.CreateTransaction())
            {
                otherId = new DeniedBuilder(transaction).WithDefaultWorkspaceProperty("OtherProp").Build().Id;
                transaction.Derive();
                transaction.Commit();
            }

            var session = this.Workspace.CreateSession();
            var pull = new Pull { Extent = new Filter(this.M.Denied) };
            var denied = (await session.PullAsync(pull)).GetCollection<Denied>().Single(v => v.Id != otherId);
            var version = denied.Strategy.Version;
            Assert.Equal("DefaultWorkspaceProp", denied.DefaultWorkspaceProperty);
            Assert.False(denied.CanWriteDefaultWorkspaceProperty);

            using (var transaction = ((Profile)this.Profile).DatabaseConnection.CreateTransaction())
            {
                var databaseObject = (Allors.Database.Domain.Denied)transaction.Instantiate(denied.Id);
                var meta = databaseObject.M.Denied;
                var permissions = new Permissions(transaction);
                var write = permissions.Get(meta, meta.DefaultWorkspaceProperty, Operations.Write);
                var read = permissions.Get(meta, meta.DefaultWorkspaceProperty, Operations.Read);
                var revocation = databaseObject.Revocations.Single(v => v.DeniedPermissions.Contains(write));
                revocation.RemoveDeniedPermission(write);
                if (editBeforeRevocation)
                {
                    transaction.Commit();
                    Assert.False((await session.PullAsync(pull)).HasErrors);
                    Assert.Equal("DefaultWorkspaceProp", denied.DefaultWorkspaceProperty);
                    Assert.True(denied.CanWriteDefaultWorkspaceProperty);
                    denied.DefaultWorkspaceProperty = "Changed";
                }

                if (conflict)
                {
                    databaseObject.DefaultWorkspaceProperty = "Database change";
                }

                revocation.AddDeniedPermission(read);

                // The other object changes as well, so that the next pull rebuilds both records.
                ((Allors.Database.Domain.Denied)transaction.Instantiate(otherId)).DefaultWorkspaceProperty = "OtherChanged";
                transaction.Commit();
            }

            if (scenario == "fresh connection")
            {
                session = this.Profile.CreateExclusiveWorkspace().CreateSession();
            }

            var result = await session.PullAsync(pull);
            Assert.Equal(conflict, result.HasErrors);
            if (conflict)
            {
                Assert.Same(denied.Strategy, Assert.Single(result.MergeErrors).Strategy);
                Assert.Equal(version, denied.Strategy.Version);
            }

            var denieds = result.GetCollection<Denied>();
            Assert.Equal("OtherChanged", denieds.Single(v => v.Id == otherId).DefaultWorkspaceProperty);
            denied = denieds.Single(v => v.Id != otherId);
            Assert.False(denied.CanReadDefaultWorkspaceProperty);
            Assert.Null(denied.DefaultWorkspaceProperty);
            Assert.True(denied.CanWriteDefaultWorkspaceProperty);

            if (!editBeforeRevocation)
            {
                denied.DefaultWorkspaceProperty = "Changed";
            }

            var diff = Assert.IsType<IUnitDiff>(Assert.Single(denied.Strategy.Diff()), exactMatch: false);
            Assert.Null(diff.OriginalRole);
            Assert.Equal("Changed", diff.ChangedRole);

            if (scenario == "write-only conflicting edit")
            {
                using var transaction = ((Profile)this.Profile).DatabaseConnection.CreateTransaction();
                var databaseObject = (Allors.Database.Domain.Denied)transaction.Instantiate(denied.Id);
                databaseObject.DefaultWorkspaceProperty = "Concurrent change";
                transaction.Commit();
            }

            if (conflict || scenario == "write-only conflicting edit")
            {
                Assert.Same(denied.Strategy, Assert.Single((await session.PullAsync(pull)).MergeErrors).Strategy);
                Assert.Equal(version, denied.Strategy.Version);
                denied.Strategy.Reset();
                Assert.Null(denied.DefaultWorkspaceProperty);
                Assert.False((await session.PullAsync(pull)).HasErrors);
            }
        }

        [Fact]
        public async Task AssociationWithoutReadPermissionOnOneObject()
        {
            long c2Id;
            long openId;

            using (var transaction = ((Profile)this.Profile).DatabaseConnection.CreateTransaction())
            {
                // open -> c2 <- closed <- behind
                // The C1 objects open and closed have c2 in their many-to-one role, and closed has it in its one-to-one role as well.
                // behind has closed in its one-to-one role.
                var c2 = new C2Builder(transaction).Build();
                var other = new C2Builder(transaction).Build();
                var open = new C1Builder(transaction)
                    .WithC1C2Many2One(c2)
                    .WithC1C2One2One(other)
                    .WithC1C2One2Many(c2)
                    .WithC1C2One2Many(other)
                    .Build();
                var closed = new C1Builder(transaction).WithC1C2Many2One(c2).WithC1C2One2One(c2).Build();
                new C1Builder(transaction).WithC1C1One2One(closed).Build();

                // An object with a security token of its own is no longer under the default security token.
                // This token has no grant, so no user may read a role of the object.
                closed.AddSecurityToken(new SecurityTokenBuilder(transaction).Build());

                transaction.Derive();
                transaction.Commit();

                c2Id = c2.Id;
                openId = open.Id;
            }

            var m = this.M;

            Pull Along(string name, params Allors.Workspace.Meta.IPropertyType[] path) =>
                new Pull { ObjectId = c2Id, Results = new[] { new Result { Name = name, Select = new Select(path) } } };

            // The administrator may read the role of open and not of closed: the pull gives open, and nothing through closed.
            var session = this.Workspace.CreateSession();
            await session.PullAsync(new Pull
            {
                ObjectId = c2Id,
                Results = new[]
                {
                    new Result
                    {
                        Include = new[]
                        {
                            new Node(m.C2.C1WhereC1C2One2One, new[] { new Node(m.C1.C1WhereC1C1One2One) }),
                            new Node(m.C2.C1sWhereC1C2Many2One, new[] { new Node(m.C1.C1WhereC1C1One2One) }),
                        },
                    },
                },
            });

            Assert.Equal(new[] { openId }, session.Instantiate<Allors.Workspace.Domain.C1>().Select(v => v.Id));

            session = this.Workspace.CreateSession();
            var result = await session.PullAsync(
                Along("One", m.C2.C1WhereC1C2One2One),
                Along("OneThenOne", m.C2.C1WhereC1C2One2One, m.C1.C1WhereC1C1One2One));

            Assert.Empty(result.Objects);
            Assert.Empty(session.Instantiate<Allors.Workspace.Domain.C1>());

            // The second result reaches no object, and the results of a pull by id end there: the third,
            // which reaches open from c2, is not answered from the object that the first result found.
            session = this.Workspace.CreateSession();
            result = await session.PullAsync(new Pull
            {
                ObjectId = openId,
                Results = new[]
                {
                    new Result { Name = "First", Select = new Select(m.C1.C1C2Many2One) },
                    new Result { Name = "Denied", Select = new Select(m.C2.C1WhereC1C2One2One) },
                    new Result { Name = "After", Select = new Select(m.C2.C1WhereC1C2One2Many) },
                },
            });
            Assert.Single(result.Objects);
            Assert.Equal(c2Id, result.GetObject<Allors.Workspace.Domain.C2>("First").Id);

            session = this.Workspace.CreateSession();
            result = await session.PullAsync(new Pull
            {
                ObjectId = openId,
                Results = new[]
                {
                    new Result { Name = "Associated", Select = new Select(m.C1.C1C2One2Manies, m.C2.C1WhereC1C2One2One) },
                },
            });
            Assert.Equal(openId, Assert.Single(result.GetCollection<Allors.Workspace.Domain.C1>("Associated")).Id);
        }

        [Fact]
        public async Task PredicateWithoutReadPermission()
        {
            var m = this.M;
            long c2Id;
            using (var transaction = this.CreateTransaction())
            {
                c2Id = new C2Builder(transaction).Build().Id;
                transaction.Commit();
            }

            var c2 = await this.PullObject<Allors.Workspace.Domain.C2>(c2Id);

            Filter OfC1(IPredicate predicate) => new Filter(m.C1) { Predicate = predicate };

            // Each case pulls C1 objects with an extent that accepts the values below, and names one role that the
            // extent uses: the user may read every role of one object with these values, and not that role of another.
            var x = new Equals(m.C1.C1AllorsString) { Value = "x" };
            var cases = new (string Name, Extent Extent, Allors.Workspace.Meta.IRoleType Hidden)[]
            {
                ("Equals", OfC1(x), m.C1.C1AllorsString),
                ("Equals with a path", OfC1(new Equals(m.C1.C1AllorsString) { Path = m.C1.C1AllorsStringEquals }), m.C1.C1AllorsStringEquals),
                ("Equals with an object", OfC1(new Equals(m.C1.C1C2Many2One) { Object = c2 }), m.C1.C1C2Many2One),
                ("Like", OfC1(new Like(m.C1.C1AllorsString) { Value = "x%" }), m.C1.C1AllorsString),
                ("Between", OfC1(new Between(m.C1.C1AllorsInteger) { Values = new object[] { 0, 2 } }), m.C1.C1AllorsInteger),
                ("Between paths", OfC1(new Between(m.C1.C1AllorsInteger) { Paths = new Allors.Workspace.Meta.IRoleType[] { m.C1.I1AllorsInteger, m.C1.I12AllorsInteger } }), m.C1.I1AllorsInteger),
                ("GreaterThan", OfC1(new GreaterThan(m.C1.C1AllorsInteger) { Value = 0 }), m.C1.C1AllorsInteger),
                ("GreaterThan a path", OfC1(new GreaterThan(m.C1.C1AllorsInteger) { Path = m.C1.I1AllorsInteger }), m.C1.I1AllorsInteger),
                ("LessThan", OfC1(new LessThan(m.C1.C1AllorsInteger) { Value = 2 }), m.C1.C1AllorsInteger),
                ("LessThan a path", OfC1(new LessThan(m.C1.C1AllorsInteger) { Path = m.C1.I12AllorsInteger }), m.C1.I12AllorsInteger),
                ("Exists", OfC1(new Exists(m.C1.C1AllorsString)), m.C1.C1AllorsString),
                ("Instanceof", OfC1(new Instanceof(m.C1.C1C2Many2One) { ObjectType = m.C2 }), m.C1.C1C2Many2One),
                ("Contains", OfC1(new Contains(m.C1.C1C2Many2Manies) { Object = c2 }), m.C1.C1C2Many2Manies),
                ("ContainedIn", OfC1(new ContainedIn(m.C1.C1C2Many2One) { Objects = new[] { c2 } }), m.C1.C1C2Many2One),
                ("Not", OfC1(new Not(new Equals(m.C1.C1AllorsString) { Value = "y" })), m.C1.C1AllorsString),
                ("And", OfC1(new And(x, new Equals(m.C1.C1AllorsInteger) { Value = 1 })), m.C1.C1AllorsInteger),
                ("Or, the branch that the object does not match", OfC1(new Or(x, new Equals(m.C1.C1AllorsInteger) { Value = 99 })), m.C1.C1AllorsInteger),
                ("Union, the operand that the object is not in", new Union(OfC1(x), OfC1(new Equals(m.C1.C1AllorsInteger) { Value = 99 })), m.C1.C1AllorsInteger),
                ("Intersect", new Intersect(OfC1(new Exists(m.C1.C1AllorsString)), OfC1(new Exists(m.C1.C1AllorsInteger))), m.C1.C1AllorsInteger),
                ("Except, the operand that the object is not in", new Except(OfC1(new Exists(m.C1.C1AllorsString)), OfC1(new Equals(m.C1.C1AllorsInteger) { Value = 99 })), m.C1.C1AllorsInteger),
            };

            long readableId;
            long[] hiddenIds;
            using (var transaction = this.CreateTransaction())
            {
                var databaseC2 = (C2)transaction.Instantiate(c2Id);

                C1 Build() => new C1Builder(transaction)
                    .WithC1AllorsString("x")
                    .WithC1AllorsStringEquals("x")
                    .WithC1AllorsInteger(1)
                    .WithI1AllorsInteger(0)
                    .WithI12AllorsInteger(2)
                    .WithC1C2Many2One(databaseC2)
                    .WithC1C2Many2Many(databaseC2)
                    .Build();

                readableId = Build().Id;
                hiddenIds = cases.Select(v =>
                {
                    var c1 = Build();
                    Revoke(transaction, c1, v.Hidden);
                    return c1.Id;
                }).ToArray();

                transaction.Derive();
                transaction.Commit();
            }

            var answers = new List<(string Name, long[] Ids, long HiddenId)>();
            for (var i = 0; i < cases.Length; i++)
            {
                answers.Add((cases[i].Name, await this.PullIds(cases[i].Extent), hiddenIds[i]));
            }

            Assert.All(answers, v =>
            {
                Assert.Contains(readableId, v.Ids);
                Assert.DoesNotContain(v.HiddenId, v.Ids);
            });

            // A predicate that tree shaking leaves out takes no part in the extent: without its argument this Like does not
            // count the role that it names, which the user may not read on the object of the first case. The pull has
            // arguments, but none for the pattern.
            var withoutArgument = await this.PullIds(
                new Pull { Extent = OfC1(new Like(m.C1.C1AllorsString) { Parameter = "pattern" }), Arguments = new Dictionary<string, object>() },
                m.C1.PluralName);
            Assert.Contains(readableId, withoutArgument);
            Assert.Contains(hiddenIds[0], withoutArgument);
        }

        [Fact]
        public async Task SortWithoutReadPermission()
        {
            var m = this.M;
            long[] mine;
            using (var transaction = this.CreateTransaction())
            {
                mine = new[]
                {
                    new C1Builder(transaction).WithName("sorted").WithC1AllorsString("s1").WithC1AllorsInteger(1).Build().Id,
                    new C1Builder(transaction).WithName("sorted").WithC1AllorsString("s2").WithC1AllorsInteger(1).Build().Id,
                    new C1Builder(transaction).WithName("sorted").WithC1AllorsString("s2").WithC1AllorsInteger(2).Build().Id,
                };

                transaction.Derive();
                transaction.Commit();
            }

            var byString = new Filter(m.C1) { Sorting = new[] { new Sort(m.C1.C1AllorsString) } };
            var byStringThenInteger = new Filter(m.C1) { Sorting = new[] { new Sort(m.C1.C1AllorsString), new Sort(m.C1.C1AllorsInteger) } };
            var page = new Pull
            {
                Extent = new Filter(m.C1) { Predicate = new Equals(m.C1.Name) { Value = "sorted" }, Sorting = byStringThenInteger.Sorting },
                Results = new[] { new Result { Take = 2 } },
            };

            async Task<long[]> Mine(Extent extent) => (await this.PullIds(extent)).Where(mine.Contains).ToArray();

            Assert.Equal(mine, await Mine(byStringThenInteger));
            Assert.Equal(new[] { mine[0], mine[1] }, await this.PullIds(page, m.C1.PluralName));

            // An object whose sorted role the user may not read leaves the answer, and the others keep their order. It
            // leaves before the answer is paged.
            this.Revoke(mine[1], m.C1.C1AllorsString);

            Assert.Equal(new[] { mine[0], mine[2] }, await Mine(byString));
            Assert.Equal(new[] { mine[0], mine[2] }, await this.PullIds(page, m.C1.PluralName));

            // The roles of every sort count.
            this.Revoke(mine[2], m.C1.C1AllorsInteger);

            Assert.Equal(new[] { mine[0], mine[2] }, await Mine(byString));
            Assert.Equal(new[] { mine[0] }, await Mine(byStringThenInteger));
        }

        [Fact]
        public async Task AssociationPredicateWithoutReadPermission()
        {
            var m = this.M;
            var (c2Id, openId, closedId, _, ofOpenId, ofClosedId) = this.Relations();
            var mine = new[] { c2Id, ofOpenId, ofClosedId };

            var open = await this.PullObject<Allors.Workspace.Domain.C1>(openId);
            var closed = await this.PullObject<Allors.Workspace.Domain.C1>(closedId);

            // Each case pulls C2 objects with a predicate along an association, with the C2 objects of the relations that
            // the answer holds while the user may read the roles of closed, and once the user may not.
            var cases = new (string Name, IPredicate Predicate, long[] Before, long[] After)[]
            {
                ("Exists, held by closed", new Exists(m.C2.C1WhereC1C2One2One), new[] { c2Id }, Array.Empty<long>()),
                ("Exists, held by open and closed", new Exists(m.C2.C1sWhereC1C2Many2One), new[] { c2Id }, new[] { c2Id }),
                ("Contains", new Contains(m.C2.C1sWhereC1C2Many2One) { Object = closed }, new[] { c2Id }, Array.Empty<long>()),
                ("Equals", new Equals(m.C2.C1WhereC1C2One2One) { Object = closed }, new[] { c2Id }, Array.Empty<long>()),
                ("ContainedIn", new ContainedIn(m.C2.C1WhereC1C2One2Many) { Objects = new[] { open, closed } }, new[] { ofOpenId, ofClosedId }, new[] { ofOpenId }),
                ("ContainedIn a nested extent", new ContainedIn(m.C2.C1WhereC1C2One2Many) { Extent = new Filter(m.C1) }, new[] { ofOpenId, ofClosedId }, new[] { ofOpenId }),
                ("Instanceof", new Instanceof(m.C2.C1WhereC1C2One2One) { ObjectType = m.C1 }, new[] { c2Id }, Array.Empty<long>()),
                ("Not", new Not(new Exists(m.C2.C1WhereC1C2One2Many)), new[] { c2Id }, new[] { c2Id, ofClosedId }),
                ("Not Contains, held by open and closed", new Not(new Contains(m.C2.C1sWhereC1C2Many2One) { Object = open }), new[] { ofOpenId, ofClosedId }, new[] { ofOpenId, ofClosedId }),
            };

            async Task<(string Name, long[] Before, long[] After, long[] Actual)[]> Answers()
            {
                var answers = new List<(string, long[], long[], long[])>();
                foreach (var (name, predicate, before, after) in cases)
                {
                    var actual = (await this.PullIds(new Filter(m.C2) { Predicate = predicate })).Where(mine.Contains).OrderBy(v => v).ToArray();
                    answers.Add((name, before.OrderBy(v => v).ToArray(), after.OrderBy(v => v).ToArray(), actual));
                }

                return answers.ToArray();
            }

            Assert.All(await Answers(), v => Assert.Equal(v.Before, v.Actual));

            foreach (var predicate in new IPredicate[]
            {
                new Equals(m.C2.C1sWhereC1C2Many2One) { Parameter = "holder" },
                new Contains(m.C2.C1WhereC1C2One2One) { Parameter = "holder" },
            })
            {
                var pull = new Pull
                {
                    Extent = new Filter(m.C2) { Predicate = predicate },
                    Arguments = new Dictionary<string, object> { ["holder"] = long.MaxValue },
                };
                await Assert.ThrowsAsync<ArgumentException>(() => this.PullIds(pull, m.C2.PluralName));
            }

            this.Close(closedId);

            Assert.All(await Answers(), v => Assert.Equal(v.After, v.Actual));
        }

        [Fact]
        public async Task NestedExtentWithoutReadPermission()
        {
            var m = this.M;
            var (c2Id, openId, closedId, behindId, _, _) = this.Relations();

            using (var transaction = this.CreateTransaction())
            {
                ((C1)transaction.Instantiate(openId)).C1AllorsString = "y";
                ((C1)transaction.Instantiate(closedId)).C1AllorsString = "x";

                transaction.Derive();
                transaction.Commit();
            }

            // behind holds closed in its one-to-one role, and closed and open hold c2 in their many-to-one role.
            var x = new Filter(m.C1) { Predicate = new Equals(m.C1.C1AllorsString) { Value = "x" } };
            var alongRole = new Filter(m.C1) { Predicate = new ContainedIn(m.C1.C1C1One2One) { Extent = x } };
            var alongAssociation = new Filter(m.C2) { Predicate = new ContainedIn(m.C2.C1sWhereC1C2Many2One) { Extent = x } };

            Assert.Contains(behindId, await this.PullIds(alongRole));
            Assert.Contains(c2Id, await this.PullIds(alongAssociation));

            // The nested extent counts only the objects that take part in it: the user may still read the roles that
            // lead to closed, and not the role that its condition uses.
            this.Revoke(closedId, m.C1.C1AllorsString);

            Assert.DoesNotContain(behindId, await this.PullIds(alongRole));
            Assert.DoesNotContain(c2Id, await this.PullIds(alongAssociation));
        }

        [Fact]
        public async Task PredicateThroughMaskedObject()
        {
            var m = this.M;
            long untrimmed1Id;
            long untrimmed2Id;
            long untrimmedToId;
            long trimmed2Id;
            long emptyId;
            long hiddenId;
            long goneId;
            Allors.Workspace.Domain.TrimTo goneObject;

            // The mask of the setup hides the TrimFrom objects Trimmed1 and Trimmed2 and the TrimTo object Trimmed1.
            // Only the hidden Trimmed2 holds the new TrimTo object in its many-to-one role. The roles of the new TrimFrom
            // object empty hold nothing, and the new TrimTo object gone is deleted.
            using (var transaction = this.CreateTransaction())
            {
                var name = transaction.Database.Services.Get<Allors.Database.Meta.MetaPopulation>().TrimFrom.Name;
                var trimFroms = new TrimFroms(transaction);
                var untrimmed1 = trimFroms.FindBy(name, "Untrimmed1");
                untrimmed1Id = untrimmed1.Id;
                hiddenId = untrimmed1.Many2One.Id;
                var untrimmed2 = trimFroms.FindBy(name, "Untrimmed2");
                untrimmed2Id = untrimmed2.Id;
                untrimmedToId = untrimmed2.Many2One.Id;
                var trimmed2 = trimFroms.FindBy(name, "Trimmed2");
                trimmed2Id = trimmed2.Id;
                trimmed2.Many2One = new TrimToBuilder(transaction).WithName("Behind").Build();
                emptyId = new TrimFromBuilder(transaction).WithName("Empty").Build().Id;
                var gone = new TrimToBuilder(transaction).WithName("Gone").Build();
                goneId = gone.Id;

                transaction.Derive();
                transaction.Commit();

                goneObject = await this.PullObject<Allors.Workspace.Domain.TrimTo>(goneId);
                gone.Strategy.Delete();
                transaction.Derive();
                transaction.Commit();
            }

            // An association counts only objects that the mask does not hide.
            Assert.Equal(new[] { untrimmedToId }, await this.PullIds(new Filter(m.TrimTo) { Predicate = new Exists(m.TrimTo.TrimFromsWhereMany2One) }));

            // A nested extent counts only objects that the mask does not hide: the many-to-one role of untrimmed1 holds
            // the hidden TrimTo object Trimmed1.
            var holding = await this.PullIds(new Filter(m.TrimFrom) { Predicate = new ContainedIn(m.TrimFrom.Many2One) { Extent = new Filter(m.TrimTo) } });
            Assert.Equal(new[] { untrimmed2Id }, holding);
            Assert.DoesNotContain(untrimmed1Id, holding);

            // A predicate along an association that names a hidden object counts it as no object. The session cannot hold
            // the hidden object, so the pull names it by its id.
            var namingHidden = new Pull
            {
                Extent = new Filter(m.TrimTo) { Predicate = new Contains(m.TrimTo.TrimFromsWhereMany2One) { Parameter = "from" } },
                Arguments = new Dictionary<string, object> { ["from"] = trimmed2Id },
            };
            Assert.Empty(await this.PullIds(namingHidden, m.TrimTo.PluralName));

            // A predicate on a role counts a hidden object as no object, whether the role holds it or the predicate names
            // it, and so it counts an object that is gone. The roles of untrimmed1 hold only the hidden TrimTo object
            // Trimmed1, so untrimmed1 answers as empty; those of untrimmed2 hold the TrimTo object Untrimmed1.
            var none = Array.Empty<long>();
            var cases = new List<(string Name, IPredicate Predicate, object Argument, long[] Holding)>
            {
                ("Exists", new Exists(m.TrimFrom.Many2One), null, new[] { untrimmed2Id }),
                ("Exists, many", new Exists(m.TrimFrom.Many2Manies), null, new[] { untrimmed2Id }),
                ("Instanceof", new Instanceof(m.TrimFrom.Many2One) { ObjectType = m.TrimTo }, null, new[] { untrimmed2Id }),
                ("Equals, deleted workspace object", new Equals(m.TrimFrom.Many2One) { Object = goneObject }, null, none),
                ("Contains, deleted workspace object", new Contains(m.TrimFrom.Many2Manies) { Object = goneObject }, null, none),
                ("Equals itself, deleted workspace object", new Equals { Object = goneObject }, null, none),
                ("Equals itself, deleted workspace object, after a nested extent", new And(new ContainedIn(m.TrimFrom.Many2One) { Extent = new Filter(m.TrimTo) }, new Equals { Object = goneObject }), null, none),
            };

            foreach (var (name, unseenId) in new[] { ("hidden", hiddenId), ("gone", goneId) })
            {
                cases.Add(($"Equals, {name}", new Equals(m.TrimFrom.Many2One) { Parameter = "to" }, unseenId, none));
                cases.Add(($"Contains, {name}", new Contains(m.TrimFrom.Many2Manies) { Parameter = "to" }, unseenId, none));
                cases.Add(($"ContainedIn, {name}", new ContainedIn(m.TrimFrom.Many2One) { Parameter = "to" }, new[] { unseenId, untrimmedToId }, new[] { untrimmed2Id }));
                cases.Add(($"ContainedIn, {name}, many", new ContainedIn(m.TrimFrom.Many2Manies) { Parameter = "to" }, new[] { unseenId, untrimmedToId }, new[] { untrimmed2Id }));
            }

            // An Equals without a property type compares the object itself: it counts the hidden TrimFrom object Trimmed2
            // as no object, as it counts an object that is gone.
            foreach (var (name, unseenId) in new[] { ("hidden", trimmed2Id), ("gone", goneId) })
            {
                cases.Add(($"Equals itself, {name}", new Equals { Parameter = "to" }, unseenId, none));
            }

            cases.Add(("Equals itself", new Equals { Parameter = "to" }, untrimmed2Id, new[] { untrimmed2Id }));

            // The Not of each predicate answers the other TrimFrom objects that the mask does not hide.
            var shownFroms = new[] { untrimmed1Id, untrimmed2Id, emptyId };
            async Task<long[]> Holding(IPredicate predicate, object argument)
            {
                var pull = new Pull
                {
                    Extent = new Filter(m.TrimFrom) { Predicate = predicate },
                    Arguments = argument != null ? new Dictionary<string, object> { ["to"] = argument } : null,
                };

                return (await this.PullIds(pull, m.TrimFrom.PluralName)).OrderBy(v => v).ToArray();
            }

            var answers = new Dictionary<string, (long[] Holding, long[] NotHolding)>();
            foreach (var v in cases)
            {
                answers[v.Name] = (await Holding(v.Predicate, v.Argument), await Holding(new Not(v.Predicate), v.Argument));
            }

            Assert.All(cases, v =>
            {
                Assert.Equal(v.Holding.OrderBy(w => w), answers[v.Name].Holding);
                Assert.Equal(shownFroms.Except(v.Holding).OrderBy(w => w), answers[v.Name].NotHolding);
            });

            foreach (var id in new[] { hiddenId, goneId })
            {
                await Assert.ThrowsAsync<ArgumentException>(() => Holding(new Equals(m.TrimFrom.Many2Manies) { Parameter = "to" }, id));
                await Assert.ThrowsAsync<ArgumentException>(() => Holding(new Contains(m.TrimFrom.Many2One) { Parameter = "to" }, id));
            }
        }

        [Fact]
        public async Task SelectAndIncludeThroughMaskedObject()
        {
            var m = this.M;
            long untrimmed1Id;
            long untrimmed2Id;
            long trimmed2Id;
            long hiddenId;
            long shownId;
            long otherId;
            long goneId;

            // The mask of the setup hides the TrimFrom objects Trimmed1 and Trimmed2 and the TrimTo object Trimmed1, which
            // untrimmed1 and the new TrimFrom object other hold in their many-to-one role, and untrimmed1 also in its
            // many-to-many role. Only the hidden Trimmed2 holds the new TrimTo object behind in its many-to-one role; it
            // holds the TrimTo object Untrimmed1 in its many-to-many role, as untrimmed2 does. The new TrimTo object gone
            // is deleted.
            using (var transaction = this.CreateTransaction())
            {
                var name = transaction.Database.Services.Get<Allors.Database.Meta.MetaPopulation>().TrimFrom.Name;
                var trimFroms = new TrimFroms(transaction);
                var untrimmed1 = trimFroms.FindBy(name, "Untrimmed1");
                untrimmed1Id = untrimmed1.Id;
                hiddenId = untrimmed1.Many2One.Id;
                var untrimmed2 = trimFroms.FindBy(name, "Untrimmed2");
                untrimmed2Id = untrimmed2.Id;
                shownId = untrimmed2.Many2One.Id;
                var trimmed2 = trimFroms.FindBy(name, "Trimmed2");
                trimmed2Id = trimmed2.Id;
                otherId = new TrimFromBuilder(transaction).WithName("Other").WithMany2One(untrimmed1.Many2One).Build().Id;
                trimmed2.Many2One = new TrimToBuilder(transaction).WithName("Behind").Build();
                var gone = new TrimToBuilder(transaction).WithName("Gone").Build();
                goneId = gone.Id;

                transaction.Derive();
                transaction.Commit();

                gone.Strategy.Delete();
                transaction.Derive();
                transaction.Commit();
            }

            Result[] SelectResult(params Allors.Workspace.Meta.IPropertyType[] propertyTypes) => new[] { new Result { Select = new Select(propertyTypes) } };

            Result[] IncludeResult(Allors.Workspace.Meta.IPropertyType propertyType, Allors.Workspace.Meta.IPropertyType nested) =>
                new[] { new Result { Include = new[] { new Node(propertyType, new[] { new Node(nested) }) } } };

            // A select and an include stop at a hidden object, and a pull does not start from one or from an object that is
            // gone, nor give one a place in a page: only objects that the user reaches through objects that the mask does
            // not hide come into the session.
            var none = Array.Empty<long>();
            var pulls = new (string Name, Pull Pull, long[] Objects)[]
            {
                ("Select through a hidden TrimFrom object", new Pull { ObjectId = shownId, Results = SelectResult(m.TrimTo.TrimFromsWhereMany2Many, m.TrimFrom.Many2One) }, new[] { shownId }),
                ("Select from an extent", new Pull { Extent = new Filter(m.TrimFrom), Results = SelectResult(m.TrimFrom.Many2One) }, new[] { shownId }),
                ("A page of an extent", new Pull { Extent = new Filter(m.TrimFrom), Results = new[] { new Result { Take = 3 } } }, new[] { untrimmed1Id, untrimmed2Id, otherId }),
                ("Include through a hidden TrimTo object", new Pull { ObjectId = untrimmed1Id, Results = IncludeResult(m.TrimFrom.Many2One, m.TrimTo.TrimFromsWhereMany2One) }, new[] { untrimmed1Id }),
                ("Include of many through a hidden TrimTo object", new Pull { ObjectId = untrimmed1Id, Results = IncludeResult(m.TrimFrom.Many2Manies, m.TrimTo.TrimFromsWhereMany2One) }, new[] { untrimmed1Id }),
                ("Include through a hidden TrimFrom object", new Pull { ObjectId = shownId, Results = IncludeResult(m.TrimTo.TrimFromsWhereMany2Many, m.TrimFrom.Many2One) }, new[] { shownId, untrimmed2Id }),
                ("A hidden TrimFrom object, with a select", new Pull { ObjectId = trimmed2Id, Results = SelectResult(m.TrimFrom.Many2One) }, none),
                ("A hidden TrimTo object", new Pull { ObjectId = hiddenId }, none),
                ("A TrimTo object that is gone", new Pull { ObjectId = goneId }, none),
            };

            var objects = new Dictionary<string, long[]>();
            foreach (var v in pulls)
            {
                var session = this.Workspace.CreateSession();
                await session.PullAsync(v.Pull);
                objects[v.Name] = session.Instantiate<IObject>(m.TrimFrom).Concat(session.Instantiate<IObject>(m.TrimTo)).Select(w => w.Id).OrderBy(w => w).ToArray();
            }

            Assert.All(pulls, v => Assert.Equal(v.Objects.OrderBy(w => w), objects[v.Name]));
        }

        [Fact]
        public async Task RoleHoldingMaskedObject()
        {
            var m = this.M;
            long untrimmedToId;

            // The mask of the setup hides the TrimTo object Trimmed1, which the roles of the TrimFrom object Untrimmed1
            // hold; those of the TrimFrom object Untrimmed2 hold the TrimTo object Untrimmed1.
            using (var transaction = this.CreateTransaction())
            {
                var name = transaction.Database.Services.Get<Allors.Database.Meta.MetaPopulation>().TrimFrom.Name;
                untrimmedToId = new TrimFroms(transaction).FindBy(name, "Untrimmed2").Many2One.Id;
            }

            var pull = new Pull
            {
                Extent = new Filter(m.TrimFrom),
                Results = new[] { new Result { Include = new[] { new Node(m.TrimFrom.Many2One), new Node(m.TrimFrom.Many2Manies) } } },
            };

            var session = this.Workspace.CreateSession();
            var trimFroms = (await session.PullAsync(pull)).GetCollection<Allors.Workspace.Domain.TrimFrom>();

            // A role leaves out an object that the mask hides, as a sync of the JSON API does.
            var untrimmed1 = trimFroms.Single(v => v.Name == "Untrimmed1");
            Assert.Null(untrimmed1.Many2One);
            Assert.Empty(untrimmed1.Many2Manies);

            var untrimmed2 = trimFroms.Single(v => v.Name == "Untrimmed2");
            Assert.Equal(untrimmedToId, untrimmed2.Many2One.Id);
            Assert.Equal(new[] { untrimmedToId }, untrimmed2.Many2Manies.Select(v => v.Id));
            session.Checkpoint();

            // Swap which target the mask hides while the objects that hold the roles keep their versions and permissions.
            long trimmedToId;
            using (var transaction = this.CreateTransaction())
            {
                var hidden = ((TrimFrom)transaction.Instantiate(untrimmed1.Id)).Many2One;
                var shown = (TrimTo)transaction.Instantiate(untrimmedToId);
                var revocation = hidden.Revocations.Single();
                hidden.RemoveRevocation(revocation);
                shown.AddRevocation(revocation);
                trimmedToId = hidden.Id;
                transaction.Derive();
                transaction.Commit();
            }

            await session.PullAsync(pull);
            Assert.Equal(trimmedToId, untrimmed1.Many2One?.Id);
            Assert.Equal(new[] { trimmedToId }, untrimmed1.Many2Manies.Select(v => v.Id));
            Assert.Null(untrimmed2.Many2One);
            Assert.Empty(untrimmed2.Many2Manies);

            var changes = session.Checkpoint();
            foreach (var role in new Allors.Workspace.Meta.IRoleType[] { m.TrimFrom.Many2One, m.TrimFrom.Many2Manies })
            {
                Assert.Equal(new[] { untrimmed1.Id, untrimmed2.Id }.OrderBy(v => v), changes.AssociationsByRoleType[role].Select(v => v.Id).OrderBy(v => v));
                Assert.Equal(new[] { trimmedToId, untrimmedToId }.OrderBy(v => v), changes.RolesByAssociationType[role.AssociationType].Select(v => v.Id).OrderBy(v => v));
            }

            // A conflict keeps the old data while applying the current mask to those roles as well.
            untrimmed1.Name = "Local edit";
            using (var transaction = this.CreateTransaction())
            {
                var owner = (TrimFrom)transaction.Instantiate(untrimmed1.Id);
                owner.Name = "Database edit";
                owner.Many2One.AddRevocation(((TrimTo)transaction.Instantiate(untrimmedToId)).Revocations.Single());
                owner.RemoveMany2Many(owner.Many2One);
                owner.Many2One = null;
                transaction.Derive();
                transaction.Commit();
            }

            Assert.Same(untrimmed1.Strategy, Assert.Single((await session.PullAsync(pull)).MergeErrors).Strategy);
            Assert.Null(untrimmed1.Many2One);
            Assert.Empty(untrimmed1.Many2Manies);

            // The baseline can still refer to objects the current record no longer holds.
            using (var transaction = this.CreateTransaction())
            {
                var previous = (TrimTo)transaction.Instantiate(trimmedToId);
                previous.RemoveRevocation(previous.Revocations.Single());
                transaction.Derive();
                transaction.Commit();
            }

            Assert.Same(untrimmed1.Strategy, Assert.Single((await session.PullAsync(pull)).MergeErrors).Strategy);
            Assert.Equal(trimmedToId, untrimmed1.Many2One?.Id);
            Assert.Equal(new[] { trimmedToId }, untrimmed1.Many2Manies.Select(v => v.Id));
        }

        [Fact]
        public async Task PreparedExtentWithoutReadPermission()
        {
            long acmeId;
            using (var transaction = this.CreateTransaction())
            {
                var name = transaction.Database.Services.Get<Allors.Database.Meta.MetaPopulation>().Organisation.Name;
                acmeId = new Organisations(transaction).FindBy(name, "Acme").Id;
            }

            var byName = new Pull
            {
                ExtentRef = Allors.Database.Configuration.PreparedExtents.OrganisationByName,
                Arguments = new Dictionary<string, object> { ["name"] = "Acme" },
            };

            Assert.Equal(new[] { acmeId }, await this.PullIds(byName, "Organisations"));

            // A user who may read no role gets the organisation without a condition, and not by its name.
            await this.Login("noacl");

            Assert.Contains(acmeId, await this.PullIds(new Filter(this.M.Organisation)));
            Assert.Empty(await this.PullIds(byName, "Organisations"));
        }

        [Fact]
        public async Task ExistsWithParameter()
        {
            var pull = new Pull
            {
                Extent = new Filter(this.M.C1) { Predicate = new Exists { Parameter = "role" } },
                Arguments = new Dictionary<string, object> { ["role"] = this.M.C1.C1AllorsString.OperandTag },
            };

            await Assert.ThrowsAnyAsync<NotSupportedException>(async () => await this.Workspace.CreateSession().PullAsync(pull));
        }

        [Fact]
        public async Task ValuesThatMayNotBeReadChangeNoAnswer()
        {
            var m = this.M;
            long closedId;
            long c2AId;
            long c2BId;

            // closed holds either the values A or the values B; the other objects keep theirs.
            using (var transaction = this.CreateTransaction())
            {
                var c2Open = new C2Builder(transaction).Build();
                c2AId = new C2Builder(transaction).Build().Id;
                c2BId = new C2Builder(transaction).Build().Id;
                new C1Builder(transaction).WithName("open").WithOrder(101).WithC1AllorsString("m").WithC1AllorsInteger(50).WithC1C2Many2One(c2Open).Build();
                var closed = new C1Builder(transaction).WithName("closed").WithOrder(103).WithC1AllorsStringEquals("x").WithI1AllorsInteger(10).Build();
                new C1Builder(transaction).WithName("behind").WithOrder(102).WithC1C1One2One(closed).Build();
                closedId = closed.Id;

                transaction.Derive();
                transaction.Commit();
            }

            void Values(bool a)
            {
                using var transaction = this.CreateTransaction();
                var closed = (C1)transaction.Instantiate(closedId);
                closed.C1AllorsString = a ? "x" : null;
                closed.C1AllorsInteger = a ? 1 : 100;
                closed.C1C2Many2One = (C2)transaction.Instantiate(a ? c2AId : c2BId);
                closed.C1C2One2One = (C2)transaction.Instantiate(a ? c2AId : c2BId);

                transaction.Derive();
                transaction.Commit();
            }

            var c2A = await this.PullObject<Allors.Workspace.Domain.C2>(c2AId);
            var closedObject = await this.PullObject<Allors.Workspace.Domain.C1>(closedId);

            Filter OfC1(IPredicate predicate) => new Filter(m.C1) { Predicate = predicate };
            Filter OfC2(IPredicate predicate) => new Filter(m.C2) { Predicate = predicate };

            var x = new Equals(m.C1.C1AllorsString) { Value = "x" };
            var open = new Equals(m.C1.Name) { Value = "open" };
            var small = new LessThan(m.C1.C1AllorsInteger) { Value = 10 };
            var large = new GreaterThan(m.C1.C1AllorsInteger) { Value = 75 };

            // Pulls of every kind; only the sorted pull is compared in the order of its answer.
            var pulls = new (string Name, Extent Extent, bool Sorted)[]
            {
                ("Equals", OfC1(x), false),
                ("Equals with a path", OfC1(new Equals(m.C1.C1AllorsString) { Path = m.C1.C1AllorsStringEquals }), false),
                ("Equals with an object", OfC1(new Equals(m.C1.C1C2Many2One) { Object = c2A }), false),
                ("Like", OfC1(new Like(m.C1.C1AllorsString) { Value = "x%" }), false),
                ("Between", OfC1(new Between(m.C1.C1AllorsInteger) { Values = new object[] { 0, 10 } }), false),
                ("GreaterThan", OfC1(large), false),
                ("GreaterThan a path", OfC1(new GreaterThan(m.C1.C1AllorsInteger) { Path = m.C1.I1AllorsInteger }), false),
                ("LessThan", OfC1(small), false),
                ("Exists", OfC1(new Exists(m.C1.C1AllorsString)), false),
                ("Not", OfC1(new Not(new Exists(m.C1.C1AllorsString))), false),
                ("Or", OfC1(new Or(x, open)), false),
                ("Sort", new Filter(m.C1) { Sorting = new[] { new Sort(m.C1.C1AllorsString), new Sort(m.C1.Order) } }, true),
                ("Exists along an association", OfC2(new Exists(m.C2.C1sWhereC1C2Many2One)), false),
                ("Contains along an association", OfC2(new Contains(m.C2.C1sWhereC1C2Many2One) { Object = closedObject }), false),
                ("Instanceof along an association", OfC2(new Instanceof(m.C2.C1WhereC1C2One2One) { ObjectType = m.C1 }), false),
                ("Nested extent", OfC1(new ContainedIn(m.C1.C1C1One2One) { Extent = OfC1(x) }), false),
                ("Nested extent along an association", OfC2(new ContainedIn(m.C2.C1sWhereC1C2Many2One) { Extent = OfC1(small) }), false),
                ("Union", new Union(OfC1(x), OfC1(open)), false),
                ("Intersect", new Intersect(OfC1(new Exists(m.C1.C1AllorsString)), OfC1(small)), false),
                ("Except", new Except(OfC1(new Exists(m.C1.Order)), OfC1(large)), false),
            };

            async Task<Dictionary<string, long[]>> Answers()
            {
                var answers = new Dictionary<string, long[]>();
                foreach (var (name, extent, sorted) in pulls)
                {
                    var ids = await this.PullIds(extent);
                    answers[name] = sorted ? ids : ids.OrderBy(v => v).ToArray();
                }

                return answers;
            }

            // While the user may read the roles of closed, every pull tells A from B.
            Values(a: true);
            var readableA = await Answers();
            Values(a: false);
            var readableB = await Answers();

            Assert.All(pulls, v => Assert.NotEqual(readableA[v.Name], readableB[v.Name]));

            // Once the user may read no role of closed, no pull does.
            this.Close(closedId);

            Values(a: true);
            var closedA = await Answers();
            Values(a: false);
            var closedB = await Answers();

            Assert.All(pulls, v => Assert.Equal(closedA[v.Name], closedB[v.Name]));
        }

        // A revocation of its own that denies every user reading one role of the object.
        private static void Revoke(ITransaction transaction, C1 c1, Allors.Workspace.Meta.IRoleType roleType)
        {
            var databaseRoleType = ((Allors.Database.Meta.IRelationType)transaction.Database.MetaPopulation.FindByTag(roleType.OperandTag)).RoleType;
            var permission = new Permissions(transaction).Get(transaction.Database.Services.Get<Allors.Database.Meta.MetaPopulation>().C1, databaseRoleType, Operations.Read);
            c1.AddRevocation(new RevocationBuilder(transaction).WithDeniedPermission(permission).Build());
        }

        private void Revoke(long c1Id, Allors.Workspace.Meta.IRoleType roleType)
        {
            using var transaction = this.CreateTransaction();
            Revoke(transaction, (C1)transaction.Instantiate(c1Id), roleType);

            transaction.Derive();
            transaction.Commit();
        }

        // An object with a security token of its own is no longer under the default security token.
        // This token has no grant, so no user may read a role of the object.
        private void Close(long c1Id)
        {
            using var transaction = this.CreateTransaction();
            ((C1)transaction.Instantiate(c1Id)).AddSecurityToken(new SecurityTokenBuilder(transaction).Build());

            transaction.Derive();
            transaction.Commit();
        }

        // open -> c2 <- closed <- behind
        // The C1 objects open and closed have c2 in their many-to-one role, and closed has it in its one-to-one role as well.
        // behind has closed in its one-to-one role. open and closed each have a C2 object of their own in their one-to-many role.
        private (long C2, long Open, long Closed, long Behind, long OfOpen, long OfClosed) Relations()
        {
            using var transaction = this.CreateTransaction();
            var c2 = new C2Builder(transaction).Build();
            var ofOpen = new C2Builder(transaction).Build();
            var ofClosed = new C2Builder(transaction).Build();
            var open = new C1Builder(transaction).WithC1C2Many2One(c2).WithC1C2One2Many(ofOpen).Build();
            var closed = new C1Builder(transaction).WithC1C2Many2One(c2).WithC1C2One2One(c2).WithC1C2One2Many(ofClosed).Build();
            var behind = new C1Builder(transaction).WithC1C1One2One(closed).Build();

            transaction.Derive();
            transaction.Commit();

            return (c2.Id, open.Id, closed.Id, behind.Id, ofOpen.Id, ofClosed.Id);
        }

        private ITransaction CreateTransaction() => ((Profile)this.Profile).DatabaseConnection.CreateTransaction();

        private async Task<T> PullObject<T>(long id) where T : class, IObject
        {
            var session = this.Workspace.CreateSession();
            await session.PullAsync(new Pull { ObjectId = id });
            return session.Instantiate<T>(id);
        }

        // The objects of a pull of the extent, in the order of the answer.
        private Task<long[]> PullIds(Extent extent) => this.PullIds(new Pull { Extent = extent }, extent.ObjectType.PluralName);

        private async Task<long[]> PullIds(Pull pull, string name)
        {
            var result = await this.Workspace.CreateSession().PullAsync(pull);
            return result.GetCollection<IObject>(name)?.Select(v => v.Id).ToArray() ?? Array.Empty<long>();
        }
    }
}

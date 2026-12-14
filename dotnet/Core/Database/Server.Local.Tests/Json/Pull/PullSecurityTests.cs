// <copyright file="ContentTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>
// <summary>Defines the ContentTests type.</summary>

namespace Tests
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using Allors;
    using Allors.Database.Data;
    using Allors.Database.Domain;
    using Allors.Database.Protocol.Json;
    using Allors.Protocol.Json;
    using Allors.Protocol.Json.Api.Pull;
    using Allors.Protocol.Json.SystemTextJson;
    using Xunit;

    public class PullSecurityTests : ApiTest, IClassFixture<Fixture>
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        public PullSecurityTests(Fixture fixture) : base(fixture) => this.UnitConvert = new UnitConvert();

        public IUnitConvert UnitConvert { get; }

        [Fact]
        public void SameWorkspace()
        {
            var m = this.M;
            this.SetUser("jane@example.com");

            var x1 = new WorkspaceXObject1Builder(this.Transaction).Build();

            this.Transaction.Commit();

            // Extent
            {
                var pull = new Pull { Extent = new Extent(m.WorkspaceXObject1) };
                var pullRequest = new PullRequest { l = new[] { pull.ToJson(this.UnitConvert) }, };

                var api = new Api(this.Transaction, "X", CancellationToken.None);
                var pullResponse = api.Pull(pullRequest);
                var wx1s = pullResponse.c["WorkspaceXObject1s"];

                Assert.Single(wx1s);

                var wx1 = wx1s.First();

                Assert.Equal(x1.Id, wx1);
            }

            // Instantiate
            {
                var pullRequest = new PullRequest
                {
                    l = new[]
                                {
                    new Allors.Protocol.Json.Data.Pull
                    {
                        o = x1.Id,
                    },
                },
                };

                var api = new Api(this.Transaction, "X", CancellationToken.None);
                var pullResponse = api.Pull(pullRequest);
                var wx1 = pullResponse.o["WorkspaceXObject1"];

                Assert.Equal(x1.Id, wx1);
            }
        }

        [Fact]
        public void DifferentWorkspace()
        {
            var m = this.M;
            this.SetUser("jane@example.com");

            var x1 = new WorkspaceXObject1Builder(this.Transaction).Build();

            this.Transaction.Commit();

            // Extent: an object type outside the workspace is refused.
            {
                var pull = new Pull { Extent = new Extent(m.WorkspaceXObject1) };

                var pullRequest = new PullRequest { l = new[] { pull.ToJson(this.UnitConvert) } };

                var api = new Api(this.Transaction, "Y", CancellationToken.None);

                Assert.Throws<InvalidRequestException>(() => api.Pull(pullRequest));
            }

            // Instantiate
            {
                var pullRequest = new PullRequest
                {
                    l = new[]
                    {
                        new Allors.Protocol.Json.Data.Pull
                        {
                            o = x1.Id,
                        },
                    },
                };

                var api = new Api(this.Transaction, "Y", CancellationToken.None);
                var pullResponse = api.Pull(pullRequest);
                Assert.Empty(pullResponse.o);
            }
        }

        [Fact]
        public void NoneWorkspace()
        {
            var m = this.M;
            this.SetUser("jane@example.com");

            var x1 = new WorkspaceXObject1Builder(this.Transaction).Build();

            this.Transaction.Commit();

            // Extent
            {
                var pull = new Pull { Extent = new Extent(m.WorkspaceXObject1) };
                var pullRequest = new PullRequest { l = new[] { pull.ToJson(this.UnitConvert) }, };

                var api = new Api(this.Transaction, "None", CancellationToken.None);
                var pullResponse = api.Pull(pullRequest);

                Assert.False(pullResponse.c.ContainsKey("WorkspaceXObject1s"));
            }

            // Instantiate
            {
                var pullRequest = new PullRequest
                {
                    l = new[]
                    {
                        new Allors.Protocol.Json.Data.Pull
                        {
                            o = x1.Id,
                        },
                    },
                };

                var api = new Api(this.Transaction, "None", CancellationToken.None);
                var pullResponse = api.Pull(pullRequest);

                Assert.Empty(pullResponse.o);
            }
        }

        [Fact]
        public void WithDeniedPermissions()
        {
            var m = this.M;
            var user = this.SetUser("jane@example.com");

            var data = new DataBuilder(this.Transaction).WithString("First").Build();
            var permissions = new Permissions(this.Transaction).Extent();
            var permission = permissions.First(v => Equals(v.Class, this.M.Data) && v.InWorkspace("Default"));
            var revocation = new RevocationBuilder(this.Transaction).WithDeniedPermission(permission).Build();
            data.AddRevocation(revocation);

            this.Transaction.Commit();

            var pull = new Pull { Extent = new Extent(m.Data) };
            var pullRequest = new PullRequest
            {
                l = new[]
                {
                    pull.ToJson(this.UnitConvert)
                },
            };

            var api = new Api(this.Transaction, "Default", CancellationToken.None);
            var pullResponse = api.Pull(pullRequest);

            var namedCollection = pullResponse.c["Datas"];

            Assert.Single(namedCollection);

            var namedObject = namedCollection.First();

            Assert.Equal(data.Id, namedObject);

            var objects = pullResponse.p;

            Assert.Single(objects);

            var @object = objects[0];

            var acls = new DatabaseAccessControl(this.Security, user);
            var acl = acls[data];

            Assert.NotNull(@object);

            Assert.Equal(data.Strategy.ObjectId, @object.i);
            Assert.Equal(data.Strategy.ObjectVersion, @object.v);
            Assert.Equal(acl.Grants.Select(v => v.Id), @object.g);
            Assert.Equal(acl.Revocations.Select(v => v.Id), @object.r);
        }

        [Fact]
        public async void WithoutDeniedPermissions()
        {
            var user = this.SetUser("jane@example.com");

            var data = new DataBuilder(this.Transaction).WithString("First").Build();

            this.Transaction.Derive();
            this.Transaction.Commit();

            var uri = new Uri(@"allors/pull", UriKind.Relative);

            var pull = new Pull { Extent = new Extent(this.M.Data) };

            var pullRequest = new PullRequest
            {
                l = new[]
                      {
                          pull.ToJson(this.UnitConvert)
                      },
            };

            var api = new Api(this.Transaction, "Default", CancellationToken.None);
            var pullResponse = api.Pull(pullRequest);

            var namedCollection = pullResponse.c["Datas"];

            Assert.Single(namedCollection);

            var namedObject = namedCollection.First();

            Assert.Equal(data.Id, namedObject);

            var objects = pullResponse.p;

            Assert.Single(objects);

            var @object = objects[0];

            var acls = new DatabaseAccessControl(this.Security, user);
            var acl = acls[data];

            Assert.NotNull(@object);

            Assert.Equal(data.Strategy.ObjectId, @object.i);
            Assert.Equal(data.Strategy.ObjectVersion, @object.v);
            Assert.Equal(acl.Grants.Select(v => v.Id), @object.g);
        }

        [Fact]
        public void AssociationWithoutReadPermission()
        {
            var m = this.M;
            var (c2, open, closed, behind, _, _) = this.Relations();

            var include = new PullRequest
            {
                l = new[]
                {
                    new Pull
                    {
                        Object = c2,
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
                    }.ToJson(this.UnitConvert),
                },
            };

            // One pull for each select, along one association and along two.
            Allors.Protocol.Json.Data.Pull Along(string name, params Allors.Database.Meta.IPropertyType[] path) =>
                new Pull { Object = c2, Results = new[] { new Result { Name = name, Select = new Select(path) } } }.ToJson(this.UnitConvert);

            var select = new PullRequest
            {
                l = new[]
                {
                    Along("One", m.C2.C1WhereC1C2One2One),
                    Along("Many", m.C2.C1sWhereC1C2Many2One),
                    Along("OneThenOne", m.C2.C1WhereC1C2One2One, m.C1.C1WhereC1C1One2One),
                    Along("ManyThenOne", m.C2.C1sWhereC1C2Many2One, m.C1.C1WhereC1C1One2One),
                },
            };

            // A user who may read the roles gets the associated objects.
            {
                Assert.Equal(Ids(c2, open, closed, behind), Ids(this.PullAs("jane@example.com", include).p));

                var selected = this.PullAs("jane@example.com", select);
                Assert.Equal(closed.Id, selected.o["One"]);
                Assert.Equal(Ids(open, closed), Ids(selected.c["Many"]));
                Assert.Equal(behind.Id, selected.o["OneThenOne"]);
                Assert.Equal(Ids(behind), Ids(selected.c["ManyThenOne"]));
                Assert.Equal(Ids(open, closed, behind), Ids(selected.p));
            }

            // A user who may read no role gets the object itself and nothing along its associations.
            {
                Assert.Equal(Ids(c2), Ids(this.PullAs("noacl", include).p));

                var selected = this.PullAs("noacl", select);
                Assert.Empty(selected.o);
                Assert.Empty(selected.c);
                Assert.Empty(selected.p);
            }

            // A user who may read the role of one associated object and not of the other gets the one,
            // and nothing through the other.
            {
                this.Close(closed);

                Assert.Equal(Ids(c2, open), Ids(this.PullAs("jane@example.com", include).p));

                var selected = this.PullAs("jane@example.com", select);
                Assert.Empty(selected.o);
                Assert.Equal(Ids(open), Ids(Assert.Single(selected.c).Value));
                Assert.Equal(Ids(open), Ids(selected.p));

                // The second result reaches no object, and the results of a pull by id end there: the third,
                // which reaches open from c2, is not answered from the object that the first result found.
                var chain = new Pull
                {
                    Object = open,
                    Results = new[]
                    {
                        new Result { Name = "First", Select = new Select(m.C1.C1C2Many2One) },
                        new Result { Name = "Denied", Select = new Select(m.C2.C1WhereC1C2One2One) },
                        new Result { Name = "After", Select = new Select(m.C2.C1sWhereC1C2Many2One) },
                    },
                };
                var chained = this.PullAs("jane@example.com", new PullRequest { l = new[] { chain.ToJson(this.UnitConvert) } });
                Assert.Single(chained.o);
                Assert.Equal(c2.Id, chained.o["First"]);
                Assert.Empty(chained.c);
                Assert.Equal(Ids(c2), Ids(chained.p));
            }
        }

        [Fact]
        public void IncludeAlongRoleWithoutReadPermission()
        {
            var m = this.M;
            var (c2, open, closed, _, ofOpen, ofClosed) = this.Relations();

            // A pull of a C1 object with an include of its one-to-one and one-to-many roles.
            Allors.Protocol.Json.Data.Pull Including(C1 c1) =>
                new Pull
                {
                    Object = c1,
                    Results = new[] { new Result { Include = new[] { new Node(m.C1.C1C2One2One), new Node(m.C1.C1C2One2Manies) } } },
                }.ToJson(this.UnitConvert);

            var include = new PullRequest { l = new[] { Including(open), Including(closed) } };

            // A user who may read the roles gets the objects that they hold.
            Assert.Equal(Ids(open, closed, c2, ofOpen, ofClosed), Ids(this.PullAs("jane@example.com", include).p));

            // A user who may read no role gets the objects of the pull and nothing that their roles hold.
            Assert.Equal(Ids(open, closed), Ids(this.PullAs("noacl", include).p));

            // Once read access to the one-to-one role of closed is revoked, the include leaves out the object in that role
            // and still follows the one-to-many role.
            this.Revoke(closed, m.C1.C1C2One2One);
            this.Transaction.Derive();
            this.Transaction.Commit();

            Assert.Equal(Ids(open, closed, ofOpen, ofClosed), Ids(this.PullAs("jane@example.com", include).p));

            // A user who may read the roles of one object and not of the other gets what the one holds,
            // and nothing that the other holds.
            this.Close(closed);

            Assert.Equal(Ids(open, closed, ofOpen), Ids(this.PullAs("jane@example.com", include).p));
        }

        [Fact]
        public void DependencyWithoutReadPermission()
        {
            var m = this.M;
            var (c2, open, closed, behind, ofOpen, ofClosed) = this.Relations();

            // The dependencies of the C1 objects along their one-to-one and one-to-many roles.
            var alongRoles = new PullRequest
            {
                l = new[] { new Pull { Object = open }.ToJson(this.UnitConvert), new Pull { Object = closed }.ToJson(this.UnitConvert) },
                d = new[]
                {
                    new PullDependency { o = m.C1.Tag, r = m.C1.C1C2One2One.RelationType.Tag },
                    new PullDependency { o = m.C1.Tag, r = m.C1.C1C2One2Manies.RelationType.Tag },
                },
            };

            // The dependencies of the C2 object along its one-to-one and many-to-one associations,
            // and of the C1 objects that these lead to along a one-to-one association.
            var alongAssociations = new PullRequest
            {
                l = new[] { new Pull { Object = c2 }.ToJson(this.UnitConvert) },
                d = new[]
                {
                    new PullDependency { o = m.C2.Tag, a = m.C1.C1C2One2One.RelationType.Tag },
                    new PullDependency { o = m.C2.Tag, a = m.C1.C1C2Many2One.RelationType.Tag },
                    new PullDependency { o = m.C1.Tag, a = m.C1.C1C1One2One.RelationType.Tag },
                },
            };

            // A user who may read the roles gets the objects that the dependencies lead to.
            {
                Assert.Equal(Ids(open, closed, c2, ofOpen, ofClosed), Ids(this.PullAs("jane@example.com", alongRoles).p));
                Assert.Equal(Ids(c2, open, closed, behind), Ids(this.PullAs("jane@example.com", alongAssociations).p));
            }

            // A user who may read no role gets the objects of the pull and nothing along their dependencies.
            {
                Assert.Equal(Ids(open, closed), Ids(this.PullAs("noacl", alongRoles).p));
                Assert.Equal(Ids(c2), Ids(this.PullAs("noacl", alongAssociations).p));
            }

            // A user who may read the roles of one object and not of the other gets what the one leads to,
            // and nothing along or through the other.
            {
                this.Close(closed);

                Assert.Equal(Ids(open, closed, ofOpen), Ids(this.PullAs("jane@example.com", alongRoles).p));
                Assert.Equal(Ids(c2, open), Ids(this.PullAs("jane@example.com", alongAssociations).p));
            }

            // A dependency on a unit role that the user may not read skips the composite getter.
            // On the SQL adapters that getter throws when the unit role has a value.
            {
                closed.C1AllorsString = "value";

                this.Transaction.Derive();
                this.Transaction.Commit();

                var alongUnitRole = new PullRequest
                {
                    l = new[] { new Pull { Object = closed }.ToJson(this.UnitConvert) },
                    d = new[] { new PullDependency { o = m.C1.Tag, r = m.C1.C1AllorsString.RelationType.Tag } },
                };

                Assert.Equal(Ids(closed), Ids(this.PullAs("jane@example.com", alongUnitRole).p));
            }
        }

        [Fact]
        public void DependencyToMaskedObject()
        {
            var m = this.M;

            // Two TrimFrom objects of the setup that the mask does not hide. The many-to-one role of the first
            // holds a TrimTo object that the mask hides, that of the second a TrimTo object that it does not hide.
            var first = new TrimFroms(this.Transaction).FindBy(m.TrimFrom.Name, "Untrimmed1");
            var second = new TrimFroms(this.Transaction).FindBy(m.TrimFrom.Name, "Untrimmed2");

            var pullRequest = new PullRequest
            {
                l = new[] { new Pull { Object = first }.ToJson(this.UnitConvert), new Pull { Object = second }.ToJson(this.UnitConvert) },
                d = new[] { new PullDependency { o = m.TrimFrom.Tag, r = m.TrimFrom.Many2One.RelationType.Tag } },
            };

            Assert.Equal(Ids(first, second, second.Many2One), Ids(this.PullAs("jane@example.com", pullRequest).p));
        }

        [Fact]
        public void PredicateWithoutReadPermission()
        {
            var m = this.M;
            var c2 = new C2Builder(this.Transaction).Build();

            Extent Filter(IPredicate predicate) => new Extent(m.C1) { Predicate = predicate };

            // Each case pulls C1 objects with an extent that accepts the values below, and names one role that the
            // extent uses: the user may read every role of one object with these values, and not that role of another.
            var x = new Equals(m.C1.C1AllorsString) { Value = "x" };
            var cases = new (string Name, IExtent Extent, Allors.Database.Meta.IRoleType Hidden)[]
            {
                ("Equals", Filter(x), m.C1.C1AllorsString),
                ("Equals with a path", Filter(new Equals(m.C1.C1AllorsString) { Path = m.C1.C1AllorsStringEquals }), m.C1.C1AllorsStringEquals),
                ("Equals with an object", Filter(new Equals(m.C1.C1C2Many2One) { Object = c2 }), m.C1.C1C2Many2One),
                ("Like", Filter(new Like(m.C1.C1AllorsString) { Value = "x%" }), m.C1.C1AllorsString),
                ("Between", Filter(new Between(m.C1.C1AllorsInteger) { Values = new object[] { 0, 2 } }), m.C1.C1AllorsInteger),
                // The empty values serve only the serialization of the test request: with two paths, the paths decide.
                ("Between paths", Filter(new Between(m.C1.C1AllorsInteger) { Values = Array.Empty<object>(), Paths = new Allors.Database.Meta.IRoleType[] { m.C1.I1AllorsInteger, m.C1.I12AllorsInteger } }), m.C1.I1AllorsInteger),
                ("GreaterThan", Filter(new GreaterThan(m.C1.C1AllorsInteger) { Value = 0 }), m.C1.C1AllorsInteger),
                ("GreaterThan a path", Filter(new GreaterThan(m.C1.C1AllorsInteger) { Path = m.C1.I1AllorsInteger }), m.C1.I1AllorsInteger),
                ("LessThan", Filter(new LessThan(m.C1.C1AllorsInteger) { Value = 2 }), m.C1.C1AllorsInteger),
                ("LessThan a path", Filter(new LessThan(m.C1.C1AllorsInteger) { Path = m.C1.I12AllorsInteger }), m.C1.I12AllorsInteger),
                ("Exists", Filter(new Exists(m.C1.C1AllorsString)), m.C1.C1AllorsString),
                ("Instanceof", Filter(new Instanceof(m.C1.C1C2Many2One) { ObjectType = m.C2 }), m.C1.C1C2Many2One),
                ("Contains", Filter(new Contains(m.C1.C1C2Many2Manies) { Object = c2 }), m.C1.C1C2Many2Manies),
                ("ContainedIn", Filter(new ContainedIn(m.C1.C1C2Many2One) { Objects = new[] { c2 } }), m.C1.C1C2Many2One),
                ("Not", Filter(new Not(new Equals(m.C1.C1AllorsString) { Value = "y" })), m.C1.C1AllorsString),
                ("And", Filter(new And(x, new Equals(m.C1.C1AllorsInteger) { Value = 1 })), m.C1.C1AllorsInteger),
                ("Or, the branch that the object does not match", Filter(new Or(x, new Equals(m.C1.C1AllorsInteger) { Value = 99 })), m.C1.C1AllorsInteger),
                ("Union, the operand that the object is not in", new Union(Filter(x), Filter(new Equals(m.C1.C1AllorsInteger) { Value = 99 })), m.C1.C1AllorsInteger),
                ("Intersect", new Intersect(Filter(new Exists(m.C1.C1AllorsString)), Filter(new Exists(m.C1.C1AllorsInteger))), m.C1.C1AllorsInteger),
                ("Except, the operand that the object is not in", new Except(Filter(new Exists(m.C1.C1AllorsString)), Filter(new Equals(m.C1.C1AllorsInteger) { Value = 99 })), m.C1.C1AllorsInteger),
            };

            C1 Build() => new C1Builder(this.Transaction)
                .WithC1AllorsString("x")
                .WithC1AllorsStringEquals("x")
                .WithC1AllorsInteger(1)
                .WithI1AllorsInteger(0)
                .WithI12AllorsInteger(2)
                .WithC1C2Many2One(c2)
                .WithC1C2Many2Many(c2)
                .Build();

            var readable = Build();
            var hidden = cases.Select(v =>
            {
                var c1 = Build();
                this.Revoke(c1, v.Hidden);
                return c1;
            }).ToArray();

            this.Transaction.Derive();
            this.Transaction.Commit();

            Assert.All(cases.Select((v, i) => (v.Name, v.Extent, Hidden: hidden[i])), v =>
            {
                var ids = this.PullAs("jane@example.com", v.Extent);
                Assert.Contains(readable.Id, ids);
                Assert.DoesNotContain(v.Hidden.Id, ids);
            });

            // A predicate that tree shaking leaves out takes no part in the extent: without its argument this Like does not
            // count the role that it names, which the user may not read on the object of the first case.
            var withoutArgument = this.PullAs("jane@example.com", Filter(new Like(m.C1.C1AllorsString) { Parameter = "pattern" }));
            Assert.Contains(readable.Id, withoutArgument);
            Assert.Contains(hidden[0].Id, withoutArgument);

            // The same holds for an And that depends on an argument that the pull does not give, also beside a predicate
            // along an association.
            var withoutDependency = this.PullAs("jane@example.com", Filter(new And(x, new Exists(m.C1.C1WhereC1C1One2One)) { Dependencies = new[] { "pattern" } }));
            Assert.Contains(readable.Id, withoutDependency);
            Assert.Contains(hidden[0].Id, withoutDependency);
        }

        [Fact]
        public void SortWithoutReadPermission()
        {
            var m = this.M;

            var first = new C1Builder(this.Transaction).WithName("sorted").WithC1AllorsString("s1").WithC1AllorsInteger(1).Build();
            var second = new C1Builder(this.Transaction).WithName("sorted").WithC1AllorsString("s2").WithC1AllorsInteger(1).Build();
            var third = new C1Builder(this.Transaction).WithName("sorted").WithC1AllorsString("s2").WithC1AllorsInteger(2).Build();
            var mine = new[] { first.Id, second.Id, third.Id };

            this.Transaction.Derive();
            this.Transaction.Commit();

            var byString = new Extent(m.C1) { Sorting = new[] { new Sort(m.C1.C1AllorsString) { SortDirection = SortDirection.Ascending } } };
            var byStringThenInteger = new Extent(m.C1) { Sorting = new[] { new Sort(m.C1.C1AllorsString) { SortDirection = SortDirection.Ascending }, new Sort(m.C1.C1AllorsInteger) { SortDirection = SortDirection.Ascending } } };
            var sorted = new Extent(m.C1) { Predicate = new Equals(m.C1.Name) { Value = "sorted" }, Sorting = byStringThenInteger.Sorting };

            long[] Mine(IExtent extent) => this.PullAs("jane@example.com", extent).Where(mine.Contains).ToArray();

            Assert.Equal(new[] { first.Id, second.Id, third.Id }, Mine(byStringThenInteger));
            Assert.Equal(new[] { first.Id, second.Id }, this.PullAs("jane@example.com", sorted, new Result { Take = 2 }));

            // An object whose sorted role the user may not read leaves the answer, and the others keep their order. It
            // leaves before the answer is paged.
            this.Revoke(second, m.C1.C1AllorsString);
            this.Transaction.Derive();
            this.Transaction.Commit();

            Assert.Equal(new[] { first.Id, third.Id }, Mine(byString));
            Assert.Equal(new[] { first.Id, third.Id }, this.PullAs("jane@example.com", sorted, new Result { Take = 2 }));

            // The roles of every sort count.
            this.Revoke(third, m.C1.C1AllorsInteger);
            this.Transaction.Derive();
            this.Transaction.Commit();

            Assert.Equal(new[] { first.Id, third.Id }, Mine(byString));
            Assert.Equal(new[] { first.Id }, Mine(byStringThenInteger));
        }

        [Fact]
        public void AssociationPredicateWithoutReadPermission()
        {
            var m = this.M;
            var (c2, open, closed, _, ofOpen, ofClosed) = this.Relations();
            var mine = new[] { c2.Id, ofOpen.Id, ofClosed.Id };

            // Each case pulls C2 objects with a predicate along an association, with the C2 objects of the relations that
            // the answer holds while the user may read the roles of closed, and once the user may not.
            var cases = new (string Name, IPredicate Predicate, C2[] Before, C2[] After)[]
            {
                ("Exists, held by closed", new Exists(m.C2.C1WhereC1C2One2One), new[] { c2 }, Array.Empty<C2>()),
                ("Exists, held by open and closed", new Exists(m.C2.C1sWhereC1C2Many2One), new[] { c2 }, new[] { c2 }),
                ("Contains", new Contains(m.C2.C1sWhereC1C2Many2One) { Object = closed }, new[] { c2 }, Array.Empty<C2>()),
                ("Equals", new Equals(m.C2.C1WhereC1C2One2One) { Object = closed }, new[] { c2 }, Array.Empty<C2>()),
                ("ContainedIn", new ContainedIn(m.C2.C1WhereC1C2One2Many) { Objects = new[] { open, closed } }, new[] { ofOpen, ofClosed }, new[] { ofOpen }),
                ("ContainedIn a nested extent", new ContainedIn(m.C2.C1WhereC1C2One2Many) { Extent = new Extent(m.C1) }, new[] { ofOpen, ofClosed }, new[] { ofOpen }),
                ("Instanceof", new Instanceof(m.C2.C1WhereC1C2One2One) { ObjectType = m.C1 }, new[] { c2 }, Array.Empty<C2>()),
                ("Not", new Not(new Exists(m.C2.C1WhereC1C2One2Many)), new[] { c2 }, new[] { c2, ofClosed }),
                ("Not Contains, held by open and closed", new Not(new Contains(m.C2.C1sWhereC1C2Many2One) { Object = open }), new[] { ofOpen, ofClosed }, new[] { ofOpen, ofClosed }),
            };

            long[] Mine(IPredicate predicate) => Ids(this.PullAs("jane@example.com", new Extent(m.C2) { Predicate = predicate }).Where(mine.Contains));

            Assert.All(cases, v => Assert.Equal(Ids(v.Before), Mine(v.Predicate)));

            long[] WithHolder(IPredicate predicate, long id)
            {
                var pull = new Pull { Extent = new Extent(m.C2) { Predicate = predicate } }.ToJson(this.UnitConvert);
                pull.a = new Dictionary<string, object> { ["holder"] = id };
                var response = this.PullAs("jane@example.com", new PullRequest { l = new[] { pull } });
                return response.c.TryGetValue(m.C2.PluralName, out var ids) ? ids : Array.Empty<long>();
            }

            var equals = new Equals(m.C2.C1WhereC1C2One2One) { Parameter = "holder" };
            var contains = new Contains(m.C2.C1sWhereC1C2Many2One) { Parameter = "holder" };
            Assert.Contains(c2.Id, WithHolder(equals, closed.Id));
            Assert.Contains(c2.Id, WithHolder(contains, closed.Id));
            Assert.Empty(WithHolder(equals, long.MaxValue));
            Assert.Empty(WithHolder(contains, long.MaxValue));

            Assert.Empty(Mine(new Equals(m.C2.C1WhereC1C2One2One) { Value = System.Xml.XmlConvert.ToString(long.MaxValue) }));
            var containsLiteral = new Pull { Extent = new Extent(m.C2) { Predicate = new Contains(m.C2.C1sWhereC1C2Many2One) } }.ToJson(this.UnitConvert);
            containsLiteral.e.p.ob = long.MaxValue;
            Assert.False(this.PullAs("jane@example.com", new PullRequest { l = new[] { containsLiteral } }).c.ContainsKey(m.C2.PluralName));

            this.Close(closed);

            Assert.All(cases, v => Assert.Equal(Ids(v.After), Mine(v.Predicate)));
            Assert.Empty(WithHolder(equals, closed.Id));
            Assert.Empty(WithHolder(contains, closed.Id));
        }

        [Fact]
        public void NestedExtentWithoutReadPermission()
        {
            var m = this.M;
            var (c2, open, closed, behind, _, _) = this.Relations();

            open.C1AllorsString = "y";
            closed.C1AllorsString = "x";

            this.Transaction.Derive();
            this.Transaction.Commit();

            // behind holds closed in its one-to-one role, and closed and open hold c2 in their many-to-one role.
            var x = new Extent(m.C1) { Predicate = new Equals(m.C1.C1AllorsString) { Value = "x" } };
            var alongRole = new Extent(m.C1) { Predicate = new ContainedIn(m.C1.C1C1One2One) { Extent = x } };
            var alongAssociation = new Extent(m.C2) { Predicate = new ContainedIn(m.C2.C1sWhereC1C2Many2One) { Extent = x } };

            Assert.Contains(behind.Id, this.PullAs("jane@example.com", alongRole));
            Assert.Contains(c2.Id, this.PullAs("jane@example.com", alongAssociation));

            // The nested extent counts only the objects that take part in it: the user may still read the roles that
            // lead to closed, and not the role that its condition uses.
            this.Revoke(closed, m.C1.C1AllorsString);
            this.Transaction.Derive();
            this.Transaction.Commit();

            Assert.DoesNotContain(behind.Id, this.PullAs("jane@example.com", alongRole));
            Assert.DoesNotContain(c2.Id, this.PullAs("jane@example.com", alongAssociation));
        }

        [Fact]
        public void PredicateThroughMaskedObject()
        {
            var m = this.M;

            // The mask of the setup hides the TrimFrom objects Trimmed1 and Trimmed2 and the TrimTo object Trimmed1.
            // Only the hidden Trimmed2 holds the new TrimTo object in its many-to-one role. The roles of the new TrimFrom
            // object empty hold nothing, and the new TrimTo object gone is deleted.
            var trimmed2 = new TrimFroms(this.Transaction).FindBy(m.TrimFrom.Name, "Trimmed2");
            var untrimmed1 = new TrimFroms(this.Transaction).FindBy(m.TrimFrom.Name, "Untrimmed1");
            var untrimmed2 = new TrimFroms(this.Transaction).FindBy(m.TrimFrom.Name, "Untrimmed2");
            var behind = new TrimToBuilder(this.Transaction).WithName("Behind").Build();
            trimmed2.Many2One = behind;
            var empty = new TrimFromBuilder(this.Transaction).WithName("Empty").Build();
            var gone = new TrimToBuilder(this.Transaction).WithName("Gone").Build();

            this.Transaction.Derive();
            this.Transaction.Commit();

            gone.Strategy.Delete();
            this.Transaction.Derive();
            this.Transaction.Commit();

            // An association counts only objects that the mask does not hide.
            var held = this.PullAs("jane@example.com", new Extent(m.TrimTo) { Predicate = new Exists(m.TrimTo.TrimFromsWhereMany2One) });
            Assert.Equal(Ids(untrimmed2.Many2One), Ids(held));

            // A nested extent counts only objects that the mask does not hide: the many-to-one role of untrimmed1 holds
            // the hidden TrimTo object Trimmed1.
            var holding = this.PullAs("jane@example.com", new Extent(m.TrimFrom) { Predicate = new ContainedIn(m.TrimFrom.Many2One) { Extent = new Extent(m.TrimTo) } });
            Assert.Equal(Ids(untrimmed2), Ids(holding));
            Assert.DoesNotContain(untrimmed1.Id, holding);

            // A predicate along an association that names a hidden object counts it as no object.
            Assert.Empty(this.PullAs("jane@example.com", new Extent(m.TrimTo) { Predicate = new Contains(m.TrimTo.TrimFromsWhereMany2One) { Object = trimmed2 } }));

            // A predicate on a role counts a hidden object as no object, whether the role holds it or the predicate names
            // it, and so it counts an object that is gone. The roles of untrimmed1 hold only the hidden TrimTo object
            // Trimmed1, so untrimmed1 answers as empty; those of untrimmed2 hold the TrimTo object Untrimmed1.
            var hidden = untrimmed1.Many2One;
            var shown = untrimmed2.Many2One;
            var none = Array.Empty<TrimFrom>();
            var cases = new List<(string Name, IPredicate Predicate, object Argument, TrimFrom[] Holding)>
            {
                ("Exists", new Exists(m.TrimFrom.Many2One), null, new[] { untrimmed2 }),
                ("Exists, many", new Exists(m.TrimFrom.Many2Manies), null, new[] { untrimmed2 }),
                ("Instanceof", new Instanceof(m.TrimFrom.Many2One) { ObjectType = m.TrimTo }, null, new[] { untrimmed2 }),
            };

            foreach (var (name, unseen) in new[] { ("hidden", hidden), ("gone", gone) })
            {
                cases.Add(($"Equals, {name}", new Equals(m.TrimFrom.Many2One) { Object = unseen }, null, none));
                cases.Add(($"Equals, {name}, by parameter", new Equals(m.TrimFrom.Many2One) { Parameter = "to" }, unseen.Id, none));
                cases.Add(($"Contains, {name}", new Contains(m.TrimFrom.Many2Manies) { Object = unseen }, null, none));
                cases.Add(($"Contains, {name}, by parameter", new Contains(m.TrimFrom.Many2Manies) { Parameter = "to" }, unseen.Id, none));
                cases.Add(($"ContainedIn, {name}", new ContainedIn(m.TrimFrom.Many2One) { Objects = new Allors.Database.IObject[] { unseen, shown } }, null, new[] { untrimmed2 }));
                cases.Add(($"ContainedIn, {name}, many", new ContainedIn(m.TrimFrom.Many2Manies) { Objects = new Allors.Database.IObject[] { unseen, shown } }, null, new[] { untrimmed2 }));
                cases.Add(($"ContainedIn, {name}, by parameter", new ContainedIn(m.TrimFrom.Many2One) { Parameter = "to" }, new[] { unseen.Id, shown.Id }, new[] { untrimmed2 }));
            }

            // An Equals without a property type compares the object itself: it counts the hidden TrimFrom object Trimmed2
            // as no object, as it counts an object that is gone.
            foreach (var (name, unseen) in new (string, Allors.Database.IObject)[] { ("hidden", trimmed2), ("gone", gone) })
            {
                cases.Add(($"Equals itself, {name}", new Equals { Object = unseen }, null, none));
                cases.Add(($"Equals itself, {name}, by parameter", new Equals { Parameter = "to" }, unseen.Id, none));
            }

            cases.Add(("Equals itself, by parameter", new Equals { Parameter = "to" }, untrimmed2.Id, new[] { untrimmed2 }));
            cases.Add(("Equals itself, hidden, after a nested extent", new And(new ContainedIn(m.TrimFrom.Many2One) { Extent = new Extent(m.TrimTo) }, new Equals { Object = trimmed2 }), null, none));

            // The Not of each predicate answers the other TrimFrom objects that the mask does not hide.
            var shownFroms = new[] { untrimmed1, untrimmed2, empty };
            long[] Holding(IPredicate predicate, object argument) =>
                Ids(this.PullAs("jane@example.com", new Extent(m.TrimFrom) { Predicate = predicate }, arguments: argument != null ? new Dictionary<string, object> { ["to"] = argument } : null));

            Assert.All(cases, v =>
            {
                Assert.Equal(Ids(v.Holding), Holding(v.Predicate, v.Argument));
                Assert.Equal(Ids(shownFroms.Except(v.Holding).ToArray()), Holding(new Not(v.Predicate), v.Argument));
            });

            var prepared = (Allors.Database.Configuration.PreparedExtents)this.Transaction.Database.Services.Get<Allors.Database.Services.IPreparedExtents>();
            var preparedIds = new List<Guid>();
            Guid Prepare(IExtent extent)
            {
                var id = Guid.NewGuid();
                prepared.ExtentById[id] = extent;
                preparedIds.Add(id);
                return id;
            }

            long[] PullPrepared(Guid id) => Ids(this.PullAs("jane@example.com", new PullRequest { l = new[] { new Allors.Protocol.Json.Data.Pull { er = id } } }).p);

            // The prepared extents hold objects of the transaction that prepared them. When they were prepared, the mask hid
            // trimmed2 and the TrimTo object hidden, which untrimmed1 holds, but not the TrimTo object shown.
            Guid itself;
            Guid along;
            var literals = new List<(string Name, Guid Predicate, Guid Not, TrimFrom[] Holding)>();
            using (var preparation = this.Transaction.Database.CreateTransaction())
            {
                itself = Prepare(new Extent(m.TrimFrom) { Predicate = new Equals { Object = preparation.Instantiate(trimmed2.Id) } });
                along = Prepare(new Extent(m.TrimTo) { Predicate = new Contains(m.TrimTo.TrimFromsWhereMany2One) { Object = preparation.Instantiate(trimmed2.Id) } });

                foreach (var (name, literal, holders) in new[] { ("hidden", preparation.Instantiate(hidden.Id), new[] { untrimmed1 }), ("shown", preparation.Instantiate(shown.Id), none) })
                {
                    foreach (var (form, predicate) in new (string, IPredicate)[]
                    {
                        ("Equals", new Equals(m.TrimFrom.Many2One) { Object = literal }),
                        ("Contains", new Contains(m.TrimFrom.Many2Manies) { Object = literal }),
                        ("ContainedIn", new ContainedIn(m.TrimFrom.Many2One) { Objects = new[] { literal } }),
                    })
                    {
                        literals.Add(($"{form}, {name} when prepared", Prepare(new Extent(m.TrimFrom) { Predicate = predicate }), Prepare(new Extent(m.TrimFrom) { Predicate = new Not(predicate) }), holders));
                    }
                }
            }

            try
            {
                // The literal was hidden when the extent was prepared. Its mask has since changed.
                trimmed2.RemoveRevocations();
                this.Transaction.Derive();
                this.Transaction.Commit();
                Assert.Equal(Ids(trimmed2), PullPrepared(itself));
                Assert.Equal(Ids(behind), PullPrepared(along));

                trimmed2.Strategy.Delete();
                this.Transaction.Derive();
                this.Transaction.Commit();
                Assert.Empty(PullPrepared(itself));
                Assert.Empty(PullPrepared(along));

                // The masks of the TrimTo objects swap: hidden is shown, and shown is hidden.
                var revocation = hidden.Revocations.Single();
                hidden.RemoveRevocations();
                shown.AddRevocation(revocation);
                this.Transaction.Derive();
                this.Transaction.Commit();
                Assert.All(literals, v =>
                {
                    Assert.Equal(Ids(v.Holding), PullPrepared(v.Predicate));
                    Assert.Equal(Ids(shownFroms.Except(v.Holding).ToArray()), PullPrepared(v.Not));
                });

                // A literal that is gone counts as no object.
                hidden.Strategy.Delete();
                this.Transaction.Derive();
                this.Transaction.Commit();
                Assert.All(literals, v =>
                {
                    Assert.Empty(PullPrepared(v.Predicate));
                    Assert.Equal(Ids(shownFroms), PullPrepared(v.Not));
                });
            }
            finally
            {
                preparedIds.ForEach(v => prepared.ExtentById.TryRemove(v, out _));
            }
        }

        [Fact]
        public void SelectAndIncludeThroughMaskedObject()
        {
            var m = this.M;

            // The mask of the setup hides the TrimFrom objects Trimmed1 and Trimmed2 and the TrimTo object Trimmed1, which
            // untrimmed1 and the new TrimFrom object other hold in their many-to-one role, and untrimmed1 also in its
            // many-to-many role. Only the hidden Trimmed2 holds the new TrimTo object behind in its many-to-one role; it
            // holds the TrimTo object Untrimmed1 in its many-to-many role, as untrimmed2 does. The new TrimTo object gone
            // is deleted.
            var trimmed2 = new TrimFroms(this.Transaction).FindBy(m.TrimFrom.Name, "Trimmed2");
            var untrimmed1 = new TrimFroms(this.Transaction).FindBy(m.TrimFrom.Name, "Untrimmed1");
            var untrimmed2 = new TrimFroms(this.Transaction).FindBy(m.TrimFrom.Name, "Untrimmed2");
            var hidden = untrimmed1.Many2One;
            var shown = untrimmed2.Many2One;
            var other = new TrimFromBuilder(this.Transaction).WithName("Other").WithMany2One(hidden).Build();
            trimmed2.Many2One = new TrimToBuilder(this.Transaction).WithName("Behind").Build();
            var gone = new TrimToBuilder(this.Transaction).WithName("Gone").Build();

            this.Transaction.Derive();
            this.Transaction.Commit();

            gone.Strategy.Delete();
            this.Transaction.Derive();
            this.Transaction.Commit();

            Result[] SelectResult(params Allors.Database.Meta.IPropertyType[] propertyTypes) => new[] { new Result { Select = new Select(propertyTypes) } };

            Result[] IncludeResult(Allors.Database.Meta.IPropertyType propertyType, Allors.Database.Meta.IPropertyType nested) =>
                new[] { new Result { Include = new[] { new Node(propertyType, new[] { new Node(nested) }) } } };

            // A select and an include stop at a hidden object, and a pull does not start from one or from an object that is
            // gone, nor give one a place in a page: the response holds only objects that the user reaches through objects
            // that the mask does not hide.
            var none = Array.Empty<Allors.Database.IObject>();
            var pulls = new (string Name, Pull Pull, Allors.Database.IObject[] Objects)[]
            {
                ("Select through a hidden TrimTo object", new Pull { Object = untrimmed1, Results = SelectResult(m.TrimFrom.Many2One, m.TrimTo.TrimFromsWhereMany2One) }, none),
                ("Select through a hidden TrimFrom object", new Pull { Object = shown, Results = SelectResult(m.TrimTo.TrimFromsWhereMany2Many, m.TrimFrom.Many2One) }, new[] { shown }),
                ("Select from an extent through a hidden TrimTo object", new Pull { Extent = new Extent(m.TrimFrom), Results = SelectResult(m.TrimFrom.Many2One, m.TrimTo.TrimFromsWhereMany2One) }, new[] { untrimmed2 }),
                ("A page of an extent", new Pull { Extent = new Extent(m.TrimFrom), Results = new[] { new Result { Take = 3 } } }, new Allors.Database.IObject[] { untrimmed1, untrimmed2, other }),
                ("Include through a hidden TrimTo object", new Pull { Object = untrimmed1, Results = IncludeResult(m.TrimFrom.Many2One, m.TrimTo.TrimFromsWhereMany2One) }, new[] { untrimmed1 }),
                ("Include of many through a hidden TrimTo object", new Pull { Object = untrimmed1, Results = IncludeResult(m.TrimFrom.Many2Manies, m.TrimTo.TrimFromsWhereMany2One) }, new[] { untrimmed1 }),
                ("Include through a hidden TrimFrom object", new Pull { Object = shown, Results = IncludeResult(m.TrimTo.TrimFromsWhereMany2Many, m.TrimFrom.Many2One) }, new Allors.Database.IObject[] { shown, untrimmed2 }),
                ("A hidden TrimFrom object, with a select", new Pull { Object = trimmed2, Results = SelectResult(m.TrimFrom.Many2One) }, none),
                ("A hidden TrimFrom object, with a select of many", new Pull { Object = trimmed2, Results = SelectResult(m.TrimFrom.Many2Manies) }, none),
                ("A hidden TrimTo object", new Pull { Object = hidden }, none),
                ("A hidden TrimTo object, with a select", new Pull { Object = hidden, Results = SelectResult(m.TrimTo.TrimFromsWhereMany2One) }, none),
                ("A TrimTo object that is gone", new Pull { Object = gone }, none),
                ("A TrimTo object that is gone, with a select", new Pull { Object = gone, Results = SelectResult(m.TrimTo.TrimFromsWhereMany2One) }, none),
            };

            Assert.All(pulls, v => Assert.Equal(Ids(v.Objects), Ids(this.PullAs("jane@example.com", new PullRequest { l = new[] { v.Pull.ToJson(this.UnitConvert) } }).p)));
        }

        [Fact]
        public void PreparedExtentWithoutReadPermission()
        {
            var acme = new Organisations(this.Transaction).FindBy(this.M.Organisation.Name, "Acme");

            var byName = new PullRequest
            {
                l = new[]
                {
                    new Allors.Protocol.Json.Data.Pull
                    {
                        er = Allors.Database.Configuration.PreparedExtents.OrganisationByName,
                        a = new Dictionary<string, object> { ["name"] = "Acme" },
                    },
                },
            };

            Assert.Equal(Ids(acme),Ids(this.PullAs("jane@example.com", byName).c["Organisations"]));

            // A user who may read no role gets the organisation without a condition, and not by its name.
            Assert.Contains(acme.Id, this.PullAs("noacl", new Extent(this.M.Organisation)));
            Assert.False(this.PullAs("noacl", byName).c.ContainsKey("Organisations"));

            var m = this.M.C1;
            var c1 = new C1Builder(this.Transaction)
                .WithC1AllorsString("x")
                .WithC1AllorsStringEquals("x")
                .WithC1AllorsInteger(1)
                .WithI1AllorsInteger(0)
                .WithI12AllorsInteger(2)
                .Build();
            this.Transaction.Derive();
            this.Transaction.Commit();

            var prepared = (Allors.Database.Configuration.PreparedExtents)this.Transaction.Database.Services.Get<Allors.Database.Services.IPreparedExtents>();
            var comparisons = new IPredicate[]
            {
                new Equals(m.C1AllorsString) { Value = m.C1AllorsStringEquals },
                new GreaterThan(m.C1AllorsInteger) { Value = m.I1AllorsInteger },
                new LessThan(m.C1AllorsInteger) { Value = m.I12AllorsInteger },
                new Between(m.C1AllorsInteger) { Values = new object[] { m.I1AllorsInteger, m.I12AllorsInteger } },
            };
            var requests = comparisons.Select(predicate =>
            {
                var id = Guid.NewGuid();
                prepared.ExtentById[id] = new Extent(m) { Predicate = predicate };
                return new PullRequest { l = new[] { new Allors.Protocol.Json.Data.Pull { er = id } } };
            }).ToArray();

            long[] Compared(PullRequest request) =>
                this.PullAs("jane@example.com", request).c.TryGetValue(m.PluralName, out var ids) ? ids : Array.Empty<long>();

            Assert.All(requests, request => Assert.Contains(c1.Id, Compared(request)));
            this.Revoke(c1, m.C1AllorsStringEquals);
            this.Revoke(c1, m.I1AllorsInteger);
            this.Revoke(c1, m.I12AllorsInteger);
            this.Transaction.Derive();
            this.Transaction.Commit();
            Assert.All(requests, request => Assert.DoesNotContain(c1.Id, Compared(request)));
        }

        [Fact]
        public void PredicateOnRoleInNoWorkspace()
        {
            var m = this.M;
            var jane = new People(this.Transaction).FindBy(m.Person.UserName, "jane@example.com");
            jane.UserPasswordHash = "AQAAAAEAACcQAAAAE";

            this.Transaction.Derive();
            this.Transaction.Commit();

            // No workspace names the role, so no user may read it: a condition or a sort on it answers with nothing.
            Assert.All(new[] { "jane@example.com", "noacl" }, userName =>
            {
                Assert.Empty(this.PullAs(userName, new Extent(m.Person) { Predicate = new Exists(m.Person.UserPasswordHash) }));
                Assert.Empty(this.PullAs(userName, new Extent(m.Person) { Predicate = new Like(m.Person.UserPasswordHash) { Value = "A%" } }));
                Assert.Empty(this.PullAs(userName, new Extent(m.Person) { Sorting = new[] { new Sort(m.Person.UserPasswordHash) { SortDirection = SortDirection.Ascending } } }));
            });
        }

        [Fact]
        public void InvalidRequest()
        {
            var m = this.M;
            var x1 = new WorkspaceXObject1Builder(this.Transaction).Build();

            this.Transaction.Derive();
            this.Transaction.Commit();

            Allors.Protocol.Json.Data.Pull Filter(Allors.Protocol.Json.Data.Predicate predicate = null, string tag = null, Allors.Protocol.Json.Data.Sort[] sorting = null) =>
                new Allors.Protocol.Json.Data.Pull { e = new Allors.Protocol.Json.Data.Extent { k = Allors.Protocol.Json.Data.ExtentKind.Filter, t = tag ?? m.C1.Tag, p = predicate, s = sorting } };

            Allors.Protocol.Json.Data.Predicate Predicate(Allors.Protocol.Json.Data.PredicateKind kind, string role = null, string association = null) =>
                new Allors.Protocol.Json.Data.Predicate { k = kind, r = role, a = association };

            var stringRole = m.C1.C1AllorsString.RelationType.Tag;
            var compositeRole = m.C1.C1C2Many2One.RelationType.Tag;

            Allors.Protocol.Json.Data.Pull InstanceofArgument(string type)
            {
                var pull = Filter(new Allors.Protocol.Json.Data.Predicate { k = Allors.Protocol.Json.Data.PredicateKind.InstanceOf, p = "type" });
                pull.a = new Dictionary<string, object> { ["type"] = type };
                return pull;
            }

            var outside = "names the object type WorkspaceXObject1, which has no class in this workspace.";
            var unknown = "names the tag 'unknown', which the model does not know.";

            // The message of each refusal is the one that the server shows in production as well.
            var requests = new (string Name, Allors.Protocol.Json.Data.Pull Pull, string Message)[]
            {
                ("Unknown object type", Filter(tag: "unknown"), $"The extent {unknown}"),
                ("Object type outside the workspace", Filter(tag: m.WorkspaceXObject1.Tag), $"The extent {outside}"),
                ("Object type that names a relation", Filter(tag: stringRole), $"The extent names the tag '{stringRole}', which is not the tag of an object type."),
                ("Unknown role", Filter(Predicate(Allors.Protocol.Json.Data.PredicateKind.Exists, role: "unknown")), $"The Exists predicate {unknown}"),
                ("Role that names a class", Filter(Predicate(Allors.Protocol.Json.Data.PredicateKind.Exists, role: m.C1.Tag)), $"The Exists predicate names the tag '{m.C1.Tag}', which is not the tag of a relation type."),
                ("Unknown association", Filter(Predicate(Allors.Protocol.Json.Data.PredicateKind.Exists, association: "unknown")), $"The Exists predicate {unknown}"),
                ("Between without a role", Filter(Predicate(Allors.Protocol.Json.Data.PredicateKind.Between, association: compositeRole)), "The Between predicate needs a role."),
                ("GreaterThan without a role", Filter(Predicate(Allors.Protocol.Json.Data.PredicateKind.GreaterThan, association: compositeRole)), "The GreaterThan predicate needs a role."),
                ("LessThan without a role", Filter(Predicate(Allors.Protocol.Json.Data.PredicateKind.LessThan, association: compositeRole)), "The LessThan predicate needs a role."),
                ("Like without a role", Filter(Predicate(Allors.Protocol.Json.Data.PredicateKind.Like, association: compositeRole)), "The Like predicate needs a role."),
                ("Unknown path", Filter(new Allors.Protocol.Json.Data.Predicate { k = Allors.Protocol.Json.Data.PredicateKind.Equals, r = stringRole, pa = "unknown" }), $"The Equals predicate {unknown}"),
                ("Unknown sort", Filter(sorting: new[] { new Allors.Protocol.Json.Data.Sort { r = "unknown" } }), $"The sort {unknown}"),
                ("Instanceof of an object type outside the workspace", Filter(new Allors.Protocol.Json.Data.Predicate { k = Allors.Protocol.Json.Data.PredicateKind.InstanceOf, r = compositeRole, o = m.WorkspaceXObject1.Tag }), $"The InstanceOf predicate {outside}"),
                ("Instanceof argument outside the workspace", InstanceofArgument(m.WorkspaceXObject1.Tag), $"The InstanceOf predicate {outside}"),
                ("Instanceof argument naming a relation", InstanceofArgument(stringRole), $"The InstanceOf predicate names the tag '{stringRole}', which is not the tag of an object type."),
                ("Unknown Instanceof argument", InstanceofArgument("unknown"), $"The InstanceOf predicate {unknown}"),
                ("Equals along a to-many association", Filter(Predicate(Allors.Protocol.Json.Data.PredicateKind.Equals, association: compositeRole), m.C2.Tag), "The Equals predicate needs an association with multiplicity one."),
                ("Contains along a to-one association", Filter(Predicate(Allors.Protocol.Json.Data.PredicateKind.Contains, association: m.C1.C1C2One2One.RelationType.Tag), m.C2.Tag), "The Contains predicate needs an association with multiplicity many."),
                ("Equals along a to-many role", Filter(new Allors.Protocol.Json.Data.Predicate { k = Allors.Protocol.Json.Data.PredicateKind.Equals, r = m.C1.C1C2Many2Manies.RelationType.Tag, ob = long.MaxValue }), "The Equals predicate needs a role with multiplicity one."),
                ("Contains along a to-one role", Filter(new Allors.Protocol.Json.Data.Predicate { k = Allors.Protocol.Json.Data.PredicateKind.Contains, r = compositeRole, ob = long.MaxValue }), "The Contains predicate needs a role with multiplicity many."),
                ("Nested extent of an object type outside the workspace", Filter(new Allors.Protocol.Json.Data.Predicate { k = Allors.Protocol.Json.Data.PredicateKind.ContainedIn, r = compositeRole, e = new Allors.Protocol.Json.Data.Extent { k = Allors.Protocol.Json.Data.ExtentKind.Filter, t = m.WorkspaceXObject1.Tag } }), $"The extent {outside}"),
                ("Exists with a parameter", new Allors.Protocol.Json.Data.Pull
                {
                    e = new Allors.Protocol.Json.Data.Extent { k = Allors.Protocol.Json.Data.ExtentKind.Filter, t = m.C1.Tag, p = new Allors.Protocol.Json.Data.Predicate { k = Allors.Protocol.Json.Data.PredicateKind.Exists, p = "role" } },
                    a = new Dictionary<string, object> { ["role"] = stringRole },
                }, "The Exists predicate of a pull takes no parameter: name its role or association instead."),
                ("Object type of a pull outside the workspace", new Allors.Protocol.Json.Data.Pull { t = m.WorkspaceXObject1.Tag, o = x1.Id }, $"The pull {outside}"),
                ("Unknown role of a select", new Allors.Protocol.Json.Data.Pull { o = x1.Id, r = new[] { new Allors.Protocol.Json.Data.Result { s = new Allors.Protocol.Json.Data.Select { r = "unknown" } } } }, $"The select {unknown}"),
                ("Unknown role of an include", new Allors.Protocol.Json.Data.Pull { o = x1.Id, r = new[] { new Allors.Protocol.Json.Data.Result { i = new[] { new Allors.Protocol.Json.Data.Node { r = "unknown" } } } } }, $"The node {unknown}"),
            };

            Assert.All(requests, v => Assert.Equal(v.Message, Assert.Throws<InvalidRequestException>(() => this.PullAs("jane@example.com", new PullRequest { l = new[] { v.Pull } })).Message));

            var stale = new Allors.Protocol.Json.Data.Pull { o = long.MaxValue };
            Assert.Equal($"The extent {unknown}", Assert.Throws<InvalidRequestException>(() => new[] { stale, Filter(tag: "unknown") }.FromJson(this.Transaction, this.UnitConvert)).Message);

            var prepared = (Allors.Database.Configuration.PreparedExtents)this.Transaction.Database.Services.Get<Allors.Database.Services.IPreparedExtents>();
            var id = Guid.NewGuid();
            prepared.ExtentById[id] = new Extent(m.C1) { Predicate = new Instanceof { Parameter = "type" } };
            try
            {
                var pull = new Allors.Protocol.Json.Data.Pull { er = id, a = new Dictionary<string, object> { ["type"] = m.WorkspaceXObject1.Tag } };
                var request = new PullRequest { l = new[] { pull } };
                Assert.Equal($"The InstanceOf predicate {outside}", Assert.Throws<InvalidRequestException>(() => this.PullAs("jane@example.com", request)).Message);
                pull.a["type"] = m.C1.Id.ToString();
                Assert.Contains(m.C1.PluralName, this.PullAs("jane@example.com", request).c.Keys);
                pull.a.Clear();
                Assert.Contains(m.C1.PluralName, this.PullAs("jane@example.com", request).c.Keys);

                IExtent[] withExistsParameter =
                {
                    new Extent(m.C1)
                    {
                        Predicate = new ContainedIn(m.C1.C1C2Many2One)
                        {
                            Extent = new Extent(m.C2) { Predicate = new Not(new Exists { Parameter = "role" }) },
                        },
                    },
                    new Extent(m.C1) { Predicate = new And(new Exists { Parameter = "role" }) },
                    new Extent(m.C1) { Predicate = new Or(new Exists { Parameter = "role" }) },
                    new Union(new Extent(m.C1), new Extent(m.C1) { Predicate = new Exists { Parameter = "role" } }),
                };
                const string existsMessage = "The Exists predicate of a pull takes no parameter: name its role or association instead.";
                foreach (var extent in withExistsParameter)
                {
                    prepared.ExtentById[id] = extent;
                    pull.a["role"] = stringRole;
                    Assert.Equal(existsMessage, Assert.Throws<InvalidRequestException>(() => this.PullAs("jane@example.com", request)).Message);
                    pull.a.Clear();
                    Assert.Equal(existsMessage, Assert.Throws<InvalidRequestException>(() => this.PullAs("jane@example.com", request)).Message);
                }

                // Untrimmed2 is the only visible holder of the object that the list or the parameter names, with or without the
                // nested extent's argument.
                var holder = new TrimFroms(this.Transaction).FindBy(m.TrimFrom.Name, "Untrimmed2");
                var withObjects = new Extent(m.TrimFrom)
                {
                    Predicate = new ContainedIn(m.TrimFrom.Many2One)
                    {
                        Objects = new[] { holder.Many2One },
                        Extent = new Extent(m.TrimTo) { Predicate = new Exists { Parameter = "role" } },
                    },
                };
                var withParameter = new Extent(m.TrimFrom)
                {
                    Predicate = new ContainedIn(m.TrimFrom.Many2One)
                    {
                        Parameter = "objects",
                        Extent = new Extent(m.TrimTo) { Predicate = new Exists { Parameter = "role" } },
                    },
                };
                var listed = new Dictionary<string, object> { ["objects"] = new[] { holder.Many2One.Id } };
                foreach (var (extent, given) in new[] { (withObjects, new Dictionary<string, object>()), (withParameter, listed) })
                {
                    prepared.ExtentById[id] = extent;
                    foreach (var arguments in new[] { new Dictionary<string, object>(given) { ["role"] = stringRole }, new Dictionary<string, object>(given) })
                    {
                        Assert.Equal(Ids(holder), this.PullAs("jane@example.com", extent, arguments: arguments));
                        pull.a = arguments;
                        Assert.Equal(Ids(holder), this.PullAs("jane@example.com", request).c[m.TrimFrom.PluralName]);
                    }
                }
            }
            finally
            {
                prepared.ExtentById.TryRemove(id, out _);
            }
        }

        [Fact]
        public void StandaloneExtentWithExistsParameter()
        {
            var extent = new Extent(this.M.C1) { Predicate = new Exists { Parameter = "role" } };
            var json = extent.ToJson(this.UnitConvert);
            var decoded = Assert.IsType<Extent>(json.FromJson(this.Transaction, this.UnitConvert));
            Assert.Equal("role", Assert.IsType<Exists>(decoded.Predicate).Parameter);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void StandaloneExtentWithDeletedObject(bool contains, bool withParameter)
        {
            var deleted = new C2Builder(this.Transaction).Build();
            var other = new C2Builder(this.Transaction).Build();
            var c1 = new C1Builder(this.Transaction).WithC1C2Many2One(other).WithC1C2Many2Many(other).Build();
            this.Transaction.Commit();

            var parameter = withParameter ? "c2" : null;
            IPredicate predicate = contains
                ? new Contains(this.M.C1.C1C2Many2Manies) { Object = deleted, Parameter = parameter }
                : new Equals(this.M.C1.C1C2Many2One) { Object = deleted, Parameter = parameter };
            var json = new Extent(this.M.C1) { Predicate = predicate }.ToJson(this.UnitConvert);
            deleted.Strategy.Delete();
            this.Transaction.Commit();

            // An extent stored as JSON can outlive an object that its comparison names; an argument still names the object.
            var extent = json.FromJson(this.Transaction, this.UnitConvert);
            var arguments = withParameter ? new Arguments(new Dictionary<string, object> { ["c2"] = other.Id }, this.UnitConvert) : null;
            Assert.Equal(withParameter ? new Allors.Database.IObject[] { c1 } : Array.Empty<Allors.Database.IObject>(), extent.Build(this.Transaction, arguments).ToArray());
        }

        [Fact]
        public void ValuesThatMayNotBeReadChangeNoAnswer()
        {
            var m = this.M;

            // closed holds either the values A or the values B; the other objects keep theirs.
            var c2Open = new C2Builder(this.Transaction).Build();
            var c2A = new C2Builder(this.Transaction).Build();
            var c2B = new C2Builder(this.Transaction).Build();
            new C1Builder(this.Transaction).WithName("open").WithOrder(101).WithC1AllorsString("m").WithC1AllorsInteger(50).WithC1C2Many2One(c2Open).Build();
            var closed = new C1Builder(this.Transaction).WithName("closed").WithOrder(103).WithC1AllorsStringEquals("x").WithI1AllorsInteger(10).Build();
            new C1Builder(this.Transaction).WithName("behind").WithOrder(102).WithC1C1One2One(closed).Build();

            void Values(bool a)
            {
                closed.C1AllorsString = a ? "x" : null;
                closed.C1AllorsInteger = a ? 1 : 100;
                closed.C1C2Many2One = a ? c2A : c2B;
                closed.C1C2One2One = a ? c2A : c2B;

                this.Transaction.Derive();
                this.Transaction.Commit();
            }

            Extent OfC1(IPredicate predicate) => new Extent(m.C1) { Predicate = predicate };
            Extent OfC2(IPredicate predicate) => new Extent(m.C2) { Predicate = predicate };

            var x = new Equals(m.C1.C1AllorsString) { Value = "x" };
            var open = new Equals(m.C1.Name) { Value = "open" };
            var small = new LessThan(m.C1.C1AllorsInteger) { Value = 10 };
            var large = new GreaterThan(m.C1.C1AllorsInteger) { Value = 75 };

            // Pulls of every kind; only the sorted pull is compared in the order of its answer.
            var pulls = new (string Name, IExtent Extent, bool Sorted)[]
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
                ("Sort", new Extent(m.C1) { Sorting = new[] { new Sort(m.C1.C1AllorsString) { SortDirection = SortDirection.Ascending }, new Sort(m.C1.Order) { SortDirection = SortDirection.Ascending } } }, true),
                ("Exists along an association", OfC2(new Exists(m.C2.C1sWhereC1C2Many2One)), false),
                ("Contains along an association", OfC2(new Contains(m.C2.C1sWhereC1C2Many2One) { Object = closed }), false),
                ("Instanceof along an association", OfC2(new Instanceof(m.C2.C1WhereC1C2One2One) { ObjectType = m.C1 }), false),
                ("Nested extent", OfC1(new ContainedIn(m.C1.C1C1One2One) { Extent = OfC1(x) }), false),
                ("Nested extent along an association", OfC2(new ContainedIn(m.C2.C1sWhereC1C2Many2One) { Extent = OfC1(small) }), false),
                ("Union", new Union(OfC1(x), OfC1(open)), false),
                ("Intersect", new Intersect(OfC1(new Exists(m.C1.C1AllorsString)), OfC1(small)), false),
                ("Except", new Except(OfC1(new Exists(m.C1.Order)), OfC1(large)), false),
            };

            Dictionary<string, long[]> Answers() => pulls.ToDictionary(v => v.Name, v =>
            {
                var ids = this.PullAs("jane@example.com", v.Extent);
                return v.Sorted ? ids : Ids(ids);
            });

            // While the user may read the roles of closed, every pull tells A from B.
            Values(a: true);
            var readableA = Answers();
            Values(a: false);
            var readableB = Answers();

            Assert.All(pulls, v => Assert.NotEqual(readableA[v.Name], readableB[v.Name]));

            // Once the user may read no role of closed, no pull does.
            this.Close(closed);

            Values(a: true);
            var closedA = Answers();
            Values(a: false);
            var closedB = Answers();

            Assert.All(pulls, v => Assert.Equal(closedA[v.Name], closedB[v.Name]));
        }

        private static long[] Ids(params Allors.Database.IObject[] objects) => Ids(objects.Select(v => v.Id));

        private static long[] Ids(IEnumerable<PullResponseObject> objects) => Ids(objects.Select(v => v.i));

        private static long[] Ids(IEnumerable<long> ids) => ids.OrderBy(v => v).ToArray();

        // open -> c2 <- closed <- behind
        // The C1 objects open and closed have c2 in their many-to-one role, and closed has it in its one-to-one role as well.
        // behind has closed in its one-to-one role. open and closed each have a C2 object of their own in their one-to-many role.
        private (C2 C2, C1 Open, C1 Closed, C1 Behind, C2 OfOpen, C2 OfClosed) Relations()
        {
            var c2 = new C2Builder(this.Transaction).Build();
            var ofOpen = new C2Builder(this.Transaction).Build();
            var ofClosed = new C2Builder(this.Transaction).Build();
            var open = new C1Builder(this.Transaction).WithC1C2Many2One(c2).WithC1C2One2Many(ofOpen).Build();
            var closed = new C1Builder(this.Transaction).WithC1C2Many2One(c2).WithC1C2One2One(c2).WithC1C2One2Many(ofClosed).Build();
            var behind = new C1Builder(this.Transaction).WithC1C1One2One(closed).Build();

            this.Transaction.Derive();
            this.Transaction.Commit();

            return (c2, open, closed, behind, ofOpen, ofClosed);
        }

        // An object with a security token of its own is no longer under the default security token.
        // This token has no grant, so no user may read a role of the object.
        private void Close(C1 c1)
        {
            c1.AddSecurityToken(new SecurityTokenBuilder(this.Transaction).Build());

            this.Transaction.Derive();
            this.Transaction.Commit();
        }

        // A revocation of its own that denies every user reading one role of the object.
        private void Revoke(C1 c1, Allors.Database.Meta.IRoleType roleType)
        {
            var permission = new Permissions(this.Transaction).Get(this.M.C1, roleType, Operations.Read);
            c1.AddRevocation(new RevocationBuilder(this.Transaction).WithDeniedPermission(permission).Build());
        }

        private PullResponse PullAs(string userName, PullRequest pullRequest)
        {
            this.SetUser(userName);

            return new Api(this.Transaction, "Default", CancellationToken.None).Pull(pullRequest);
        }

        // The objects of a pull of the extent, or of its result when one is given, in the order of the answer. The request goes
        // through JSON, as it does over HTTP.
        private long[] PullAs(string userName, IExtent extent, Result result = null, Dictionary<string, object> arguments = null)
        {
            var pull = new Pull { Extent = extent, Results = result != null ? new[] { result } : null }.ToJson(this.UnitConvert);
            pull.a = arguments;
            var json = JsonSerializer.Serialize(new PullRequest { l = new[] { pull } }, JsonOptions);
            var pullResponse = this.PullAs(userName, JsonSerializer.Deserialize<PullRequest>(json, JsonOptions));
            return pullResponse.c.TryGetValue(extent.ObjectType.PluralName, out var ids) ? ids : Array.Empty<long>();
        }
    }
}

// <copyright file="ChangeSetTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>
// <summary>
//
// </summary>

namespace Tests.Workspace
{
    using System.Linq;
    using System.Threading.Tasks;
    using Allors.Workspace.Data;
    using Allors.Workspace.Domain;
    using Xunit;

    public abstract class ChangeSetTests : Test
    {
        protected ChangeSetTests(Fixture fixture) : base(fixture) { }

        [Fact]
        public async void CreatingChangeSetAfterCreatingSession()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var changeSet = session.Checkpoint();

            Assert.Empty(changeSet.Instantiated);
        }

        [Fact]
        public async void Instantiated()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);

            var changeSet = session.Checkpoint();

            Assert.Single(changeSet.Instantiated);

            var c1a = result.GetCollection<C1>()[0];

            Assert.Equal(c1a.Strategy, changeSet.Instantiated.First());
        }


        [Fact]
        public async void ChangeSetAfterPush()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);
            var c1a = result.GetCollection<C1>()[0];

            c1a.C1AllorsString = "X";

            await session.PushAsync();

            var changeSet = session.Checkpoint();

            Assert.Single(changeSet.AssociationsByRoleType);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ChangeSetPushChangeNoPush(bool reset)
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);
            var c1a_1 = result.GetCollection<C1>()[0];

            c1a_1.C1AllorsString = "X";

            await session.PushAsync();

            var changeSet = session.Checkpoint();
            Assert.Single(changeSet.AssociationsByRoleType);

            result = await session.PullAsync(pull);
            var c1a_2 = result.GetCollection<C1>()[0];

            c1a_2.C1AllorsString = "Y";

            if (reset)
            {
                // The previous checkpoint already saw X, which the pull confirmed.
                c1a_2.Strategy.Reset();
                Assert.Equal("X", c1a_2.C1AllorsString);
                Assert.Empty(session.Checkpoint().AssociationsByRoleType);
                return;
            }

            changeSet = session.Checkpoint();

            Assert.Single(changeSet.AssociationsByRoleType);
        }

        [Fact]
        public async void ChangeSetPushChangePush()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);
            var c1a_1 = result.GetCollection<C1>()[0];

            c1a_1.C1AllorsString = "X";

            await session.PushAsync();

            var changeSet = session.Checkpoint();
            Assert.Single(changeSet.AssociationsByRoleType);

            result = await session.PullAsync(pull);
            var c1a_2 = result.GetCollection<C1>()[0];

            c1a_2.C1AllorsString = "Y";

            await session.PushAsync();

            changeSet = session.Checkpoint();

            Assert.Single(changeSet.AssociationsByRoleType);
        }

        [Fact]
        public async void ChangeSetAfterPushWithNoChanges()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var c1a = session.Create<C1>();

            await session.PushAsync();
            var changeSet = session.Checkpoint();

            Assert.Single(changeSet.Created);

            await session.PushAsync();
            changeSet = session.Checkpoint();
            Assert.Empty(changeSet.Created);

            var otherSession = this.Workspace.CreateSession();
            var pull = new Pull { ObjectId = c1a.Id };
            var stored = (await otherSession.PullAsync(pull)).GetObject<C1>();
            stored.C1AllorsString = "Changed in another session";
            Assert.False((await otherSession.PushAsync()).HasErrors);

            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Equal(stored.C1AllorsString, c1a.C1AllorsString);
            Assert.Same(c1a.Strategy, Assert.Single(session.Checkpoint().AssociationsByRoleType[this.M.C1.C1AllorsString]));
        }

        [Fact]
        public async void ChangeSetAfterPushWithPull()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);
            var c1a = result.GetCollection<C1>()[0];

            c1a.C1AllorsString = "X";

            await session.PushAsync();

            await session.PullAsync(pull);

            var changeSet = session.Checkpoint();

            Assert.Single(changeSet.AssociationsByRoleType);
        }

        [Fact]
        public async void ChangeSetAfterPushWithPullWithNoChanges()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);
            var c1a = result.GetCollection<C1>()[0];

            await session.PushAsync();
            await session.PullAsync(pull);

            var changeSet = session.Checkpoint();

            Assert.Empty(changeSet.Created);
            Assert.Empty(changeSet.AssociationsByRoleType);

            await session.PushAsync();
            changeSet = session.Checkpoint();

            Assert.Empty(changeSet.Created);
            Assert.Empty(changeSet.AssociationsByRoleType);
        }

        [Fact]
        public async void ChangeSetOne2One()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);
            var c1a = result.GetCollection<C1>()[0];
            var c1b = session.Create<C1>();
            var c1c = session.Create<C1>();

            session.Checkpoint();

            c1a.C1C1One2One = c1b;

            var changeSet = session.Checkpoint();

            Assert.Empty(changeSet.Created);
            Assert.Single(changeSet.AssociationsByRoleType);
            Assert.Single(changeSet.RolesByAssociationType);

            c1a.C1C1One2One = c1c;

            changeSet = session.Checkpoint();

            Assert.Empty(changeSet.Created);
            Assert.Single(changeSet.AssociationsByRoleType);
            Assert.Single(changeSet.RolesByAssociationType);
        }

        [Fact]
        public async void ChangeSetAfterPushOne2One()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);
            var c1a = result.GetCollection<C1>()[0];
            var c1b = session.Create<C1>();

            c1a.C1C1One2One = c1b;

            await session.PushAsync();

            var changeSet = session.Checkpoint();

            Assert.Single(changeSet.Created);
            Assert.Single(changeSet.AssociationsByRoleType);
            Assert.Single(changeSet.RolesByAssociationType);

            await session.PushAsync();
            changeSet = session.Checkpoint();

            Assert.Empty(changeSet.Created);
            Assert.Empty(changeSet.AssociationsByRoleType);
            Assert.Empty(changeSet.RolesByAssociationType);
        }

        [Fact]
        public async void ChangeSetAfterPushOne2OneRemove()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);
            var c1a = result.GetCollection<C1>().First();
            var c1b = session.Create<C1>();

            c1a.C1C1One2One = c1b;

            await session.PushAsync();
            await session.PullAsync(pull);
            session.Checkpoint();

            c1a.RemoveC1C1One2One();

            await session.PushAsync();

            var changeSet = session.Checkpoint();

            Assert.Single(changeSet.AssociationsByRoleType);
            Assert.Single(changeSet.RolesByAssociationType);
        }

        [Fact]
        public async void ChangeSetAfterPushMany2One()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);
            var c1a = result.GetCollection<C1>()[0];
            var c1b = session.Create<C1>();

            c1a.C1C1Many2One = c1b;

            await session.PushAsync();

            var changeSet = session.Checkpoint();

            Assert.Single(changeSet.Created);
            Assert.Single(changeSet.AssociationsByRoleType);
            Assert.Single(changeSet.RolesByAssociationType);

            await session.PushAsync();
            changeSet = session.Checkpoint();

            Assert.Empty(changeSet.Created);
            Assert.Empty(changeSet.AssociationsByRoleType);
            Assert.Empty(changeSet.RolesByAssociationType);
        }

        [Fact]
        public async void ChangeSetAfterPushMany2OneRemove()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);
            var c1a = result.GetCollection<C1>().First();
            var c1b = session.Create<C1>();

            await session.PushAsync();
            result = await session.PullAsync(new Pull { Object = c1b });

            c1b = result.GetObject<C1>();

            c1a.C1C1Many2One = c1b;

            await session.PushAsync();

            var changeSet = session.Checkpoint();

            Assert.Single(changeSet.Created);
            Assert.Single(changeSet.AssociationsByRoleType);
            Assert.Single(changeSet.RolesByAssociationType);

            result = await session.PullAsync(pull);

            c1a.RemoveC1C1Many2One();

            await session.PushAsync();

            changeSet = session.Checkpoint();

            Assert.Single(changeSet.AssociationsByRoleType);
            Assert.Single(changeSet.RolesByAssociationType);
        }

        [Fact]
        public async void ChangeSetAfterPushOne2Many()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);
            var c1a = result.GetCollection<C1>()[0];
            var c1b = session.Create<C1>();

            c1a.AddC1C1One2Many(c1b);

            await session.PushAsync();

            var changeSet = session.Checkpoint();

            Assert.Single(changeSet.Created);
            Assert.Single(changeSet.AssociationsByRoleType);
            Assert.Single(changeSet.RolesByAssociationType);

            await session.PushAsync();
            changeSet = session.Checkpoint();

            Assert.Empty(changeSet.Created);
            Assert.Empty(changeSet.AssociationsByRoleType);
            Assert.Empty(changeSet.RolesByAssociationType);
        }

        [Fact]
        public async void ChangeSetAfterPushOne2ManyRemove()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);
            var c1a = result.GetCollection<C1>().First();
            var c1b = session.Create<C1>();

            c1a.AddC1C1One2Many(c1b);

            await session.PushAsync();

            var changeSet = session.Checkpoint();

            Assert.Single(changeSet.Created);
            Assert.Single(changeSet.AssociationsByRoleType);
            Assert.Single(changeSet.RolesByAssociationType);

            result = await session.PullAsync(pull);

            c1a.RemoveC1C1One2Manies();

            await session.PushAsync();

            changeSet = session.Checkpoint();

            Assert.Single(changeSet.AssociationsByRoleType);
            Assert.Single(changeSet.RolesByAssociationType);
        }

        [Fact]
        public async void ChangeSetMany2Many()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);
            var c1a = result.GetCollection<C1>()[0];
            var c1b = session.Create<C1>();

            session.Checkpoint();

            c1a.AddC1C1Many2Many(c1b);

            var changeSet = session.Checkpoint();

            Assert.Empty(changeSet.Created);
            Assert.Single(changeSet.AssociationsByRoleType);
            Assert.Single(changeSet.RolesByAssociationType);

            c1a.RemoveC1C1Many2Many(c1b);

            changeSet = session.Checkpoint();

            Assert.Empty(changeSet.Created);
            Assert.Single(changeSet.AssociationsByRoleType);
            Assert.Single(changeSet.RolesByAssociationType);
        }

        [Fact]
        public async void ChangeSetAfterPushMany2Many()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);
            var c1a = result.GetCollection<C1>()[0];
            var c1b = session.Create<C1>();

            c1a.AddC1C1Many2Many(c1b);

            await session.PushAsync();

            var changeSet = session.Checkpoint();

            Assert.Single(changeSet.Created);
            Assert.Single(changeSet.AssociationsByRoleType);
            Assert.Single(changeSet.RolesByAssociationType);

            await session.PushAsync();
            changeSet = session.Checkpoint();

            Assert.Empty(changeSet.Created);
            Assert.Empty(changeSet.AssociationsByRoleType);
            Assert.Empty(changeSet.RolesByAssociationType);
        }

        [Fact]
        public async void ChangeSetAfterPushMany2ManyRemove()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);
            var c1a = result.GetCollection<C1>().First();
            var c1b = session.Create<C1>();

            c1a.AddC1C1Many2Many(c1b);

            await session.PushAsync();

            var changeSet = session.Checkpoint();

            Assert.Single(changeSet.Created);
            Assert.Single(changeSet.AssociationsByRoleType);
            Assert.Single(changeSet.RolesByAssociationType);

            await session.PushAsync();
            changeSet = session.Checkpoint();

            Assert.Empty(changeSet.Created);
            Assert.Empty(changeSet.AssociationsByRoleType);
            Assert.Empty(changeSet.RolesByAssociationType);

            result = await session.PullAsync(pull);
            Assert.False(result.HasErrors);

            c1a.RemoveC1C1Many2Manies();

            await session.PushAsync();

            changeSet = session.Checkpoint();

            Assert.Single(changeSet.AssociationsByRoleType);
            Assert.Single(changeSet.RolesByAssociationType);
        }

        [Fact]
        public async void ChangeSetAfterPullInNewSessionButNoPush()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            await session.PullAsync();

            var changeSet = session.Checkpoint();
            Assert.Empty(changeSet.AssociationsByRoleType);
            Assert.Empty(changeSet.RolesByAssociationType);
            Assert.Empty(changeSet.Instantiated);
            Assert.Empty(changeSet.Created);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ChangeSetAfterPullOfNewVersion(bool reset)
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) };
            var c1a = (await session.PullAsync(pull)).GetCollection<C1>().Single(v => v.Name == "c1A");

            if (reset)
            {
                // The pull will bring back only one of the two discarded values.
                c1a.C1AllorsString = "Changed in another session";
                c1a.C1AllorsInteger = 42;
                session.Checkpoint();
                session.Reset();
                Assert.Null(c1a.C1AllorsString);
                Assert.Null(c1a.C1AllorsInteger);
            }

            session.Checkpoint();

            var changes = 0;
            session.OnChange += (_, _) => ++changes;

            // A pull that brings no other record changes nothing.
            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Equal(0, changes);
            Assert.Empty(session.Checkpoint().AssociationsByRoleType);

            // Another session gives the object a new version, and this session has no pending edit of it.
            var otherSession = this.Workspace.CreateSession();
            var otherC1a = (await otherSession.PullAsync(pull)).GetCollection<C1>().Single(v => v.Name == "c1A");
            otherC1a.C1AllorsString = "Changed in another session";
            Assert.False((await otherSession.PushAsync()).HasErrors);

            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Equal(1, changes);
            Assert.Equal("Changed in another session", c1a.C1AllorsString);

            var changeSet = session.Checkpoint();

            Assert.Same(c1a.Strategy, Assert.Single(changeSet.AssociationsByRoleType[this.M.C1.C1AllorsString]));
            Assert.False(changeSet.AssociationsByRoleType.ContainsKey(this.M.C1.C1AllorsInteger));
        }

        [Theory]
        [InlineData(true, "Edited")]
        [InlineData(false, "Edited")]
        [InlineData(false, "Changed in another session")]
        public async Task ChangeSetAfterStrategyResetAndPullOfNewVersion(bool checkpointAfterReset, string discarded)
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) };
            var c1a = (await session.PullAsync(pull)).GetCollection<C1>().Single(v => v.Name == "c1A");

            // A checkpoint sees both edits before the object is reset.
            c1a.C1AllorsString = discarded;
            c1a.C1AllorsInteger = 42;
            session.Checkpoint();
            c1a.Strategy.Reset();
            Assert.Null(c1a.C1AllorsString);
            Assert.Null(c1a.C1AllorsInteger);
            if (checkpointAfterReset)
            {
                Assert.Empty(session.Checkpoint().AssociationsByRoleType);
            }

            // The pull brings another value for one of the two roles.
            var otherSession = this.Workspace.CreateSession();
            var otherC1a = (await otherSession.PullAsync(pull)).GetCollection<C1>().Single(v => v.Name == "c1A");
            otherC1a.C1AllorsString = "Changed in another session";
            Assert.False((await otherSession.PushAsync()).HasErrors);

            Assert.False((await session.PullAsync(pull)).HasErrors);

            var changeSet = session.Checkpoint();

            Assert.Same(c1a.Strategy, Assert.Single(changeSet.AssociationsByRoleType[this.M.C1.C1AllorsString]));
            Assert.False(changeSet.AssociationsByRoleType.ContainsKey(this.M.C1.C1AllorsInteger));
        }

        [Fact]
        public async Task ChangeSetAfterSessionResetReportsWhatCameBeforeTheReset()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();
            var pull = new Pull { Extent = new Filter(this.M.C1) };
            var c1a = (await session.PullAsync(pull)).GetCollection<C1>().Single(v => v.Name == "c1A");
            session.Checkpoint();

            // The session creates an object and a pull brings another value, both before the reset.
            var created = session.Create<C1>();

            var otherSession = this.Workspace.CreateSession();
            var otherC1a = (await otherSession.PullAsync(pull)).GetCollection<C1>().Single(v => v.Name == "c1A");
            otherC1a.C1AllorsString = "Changed in another session";
            Assert.False((await otherSession.PushAsync()).HasErrors);
            Assert.False((await session.PullAsync(pull)).HasErrors);

            session.Reset();

            // The reset takes no checkpoint of its own.
            var changeSet = session.Checkpoint();
            Assert.Same(created.Strategy, Assert.Single(changeSet.Created));
            Assert.Same(c1a.Strategy, Assert.Single(changeSet.AssociationsByRoleType[this.M.C1.C1AllorsString]));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ChangeSetAfterResetOfACheckpointedEdit(bool sessionReset)
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();
            var pull = new Pull { Extent = new Filter(this.M.C1) };
            var c1a = (await session.PullAsync(pull)).GetCollection<C1>().Single(v => v.Name == "c1A");
            session.Checkpoint();

            var changes = 0;
            session.OnChange += (_, _) => ++changes;

            c1a.C1AllorsString = "Edited";
            Assert.Equal(1, changes);
            Assert.Single(session.Checkpoint().AssociationsByRoleType);

            if (sessionReset)
            {
                session.Reset();
            }
            else
            {
                c1a.Strategy.Reset();
            }

            // A reset raises no event, and the next checkpoint leaves out the role that it restored.
            Assert.Null(c1a.C1AllorsString);
            Assert.Equal(1, changes);
            Assert.Empty(session.Checkpoint().AssociationsByRoleType);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public async Task ChangeSetAfterResetOfAPushedObject(bool sessionReset, bool checkpointAfterReset)
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();
            var pull = new Pull { Extent = new Filter(this.M.C1) };
            var c1a = (await session.PullAsync(pull)).GetCollection<C1>().Single(v => v.Name == "c1A");
            session.Checkpoint();

            c1a.C1AllorsString = "Pushed";
            Assert.Single(session.Checkpoint().AssociationsByRoleType);
            Assert.False((await session.PushAsync()).HasErrors);

            if (sessionReset)
            {
                session.Reset();
            }
            else
            {
                c1a.Strategy.Reset();
            }

            // The pushed object has no pending edit: the reset restores nothing, and the pull brings the value that the session already showed.
            Assert.Equal("Pushed", c1a.C1AllorsString);
            if (checkpointAfterReset)
            {
                Assert.Empty(session.Checkpoint().AssociationsByRoleType);
            }

            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Equal("Pushed", c1a.C1AllorsString);
            Assert.Empty(session.Checkpoint().AssociationsByRoleType);
        }

        [Fact]
        public async Task ChangeHandlerCanReadAndCheckpointAnIncludedObject()
        {
            await this.Login("administrator");
            var session = this.Workspace.CreateSession();
            var pull = new Pull { Extent = new Filter(this.M.C1) };
            var source = (await session.PullAsync(pull)).GetCollection<C1>().Single(v => v.Name == "c1A");
            session.Checkpoint();

            var otherSession = this.Workspace.CreateSession();
            var otherSource = (await otherSession.PullAsync(new Pull { ObjectId = source.Id })).GetObject<C1>();
            var target = otherSession.Create<C1>();
            otherSource.C1C1Many2One = target;
            Assert.False((await otherSession.PushAsync()).HasErrors);

            var changes = 0;
            session.OnChange += (_, _) =>
            {
                var included = source.C1C1Many2One;
                Assert.Equal(target.Id, included.Id);
                if (++changes == 1)
                {
                    var changeSet = session.Checkpoint();
                    Assert.Same(source.Strategy, Assert.Single(changeSet.AssociationsByRoleType[this.M.C1.C1C1Many2One]));
                    Assert.Same(included.Strategy, Assert.Single(changeSet.RolesByAssociationType[this.M.C1.C1sWhereC1C1Many2One]));
                }
            };

            Assert.False((await session.PullAsync(new Pull
            {
                ObjectId = source.Id,
                Results = new[] { new Result { Include = new[] { new Node(this.M.C1.C1C1Many2One) } } },
            })).HasErrors);
            Assert.Equal(2, changes);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async void ChangeSetAfterPullOfNewVersionWithPendingRelation(bool many)
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) };
            var objects = (await session.PullAsync(pull)).GetCollection<C1>();
            var c1a = objects.Single(v => v.Name == "c1A");
            var role = objects.First(v => v != c1a && c1a.C1C1Many2One != v && !c1a.C1C1Many2Manies.Contains(v));

            session.Checkpoint();

            // Another session gives the object a new version, in a role that this session does not edit.
            var otherSession = this.Workspace.CreateSession();
            var otherC1a = (await otherSession.PullAsync(pull)).GetCollection<C1>().Single(v => v.Name == "c1A");
            otherC1a.C1AllorsString = "Changed in another session";
            Assert.False((await otherSession.PushAsync()).HasErrors);

            if (many)
            {
                c1a.AddC1C1Many2Many(role);
            }
            else
            {
                c1a.C1C1Many2One = role;
            }

            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Equal("Changed in another session", c1a.C1AllorsString);

            var changeSet = session.Checkpoint();

            Assert.Contains(c1a.Strategy, changeSet.AssociationsByRoleType[many ? this.M.C1.C1C1Many2Manies : this.M.C1.C1C1Many2One]);
            Assert.Contains(c1a.Strategy, changeSet.AssociationsByRoleType[this.M.C1.C1AllorsString]);
        }

        [Fact]
        public async void ChangeSetAfterDoubleDatabaseReset()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);
            var c1a_1 = result.GetCollection<C1>()[0];

            session.Checkpoint();

            c1a_1.C1AllorsString = "X";

            await session.PushAsync();

            result = await session.PullAsync(pull);
            Assert.False(result.HasErrors);

            var c1a_2 = result.GetCollection<C1>()[0];

            c1a_2.C1AllorsString = "Y";

            await session.PushAsync();

            c1a_2.Strategy.Reset();
            c1a_2.Strategy.Reset();

            var changeSet = session.Checkpoint();

            Assert.Empty(changeSet.Created);
            Assert.Empty(changeSet.Instantiated);
            Assert.Single(changeSet.AssociationsByRoleType);
            Assert.Empty(changeSet.RolesByAssociationType);
        }

        [Fact]
        public async void ChangeSetAfterDoubleWorkspaceReset()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var result = await session.PullAsync(pull);
            var c1a_1 = result.GetCollection<C1>()[0];

            session.Checkpoint();

            c1a_1.C1AllorsString = "X";

            await session.PushAsync();

            result = await session.PullAsync(pull);
            Assert.False(result.HasErrors);

            var c1a_2 = result.GetCollection<C1>()[0];

            c1a_2.C1AllorsString = "Y";

            await session.PushAsync();

            c1a_2.Strategy.Reset();
            c1a_2.Strategy.Reset();

            var changeSet = session.Checkpoint();

            Assert.Empty(changeSet.Created);
            Assert.Empty(changeSet.Instantiated);
            Assert.Single(changeSet.AssociationsByRoleType);
            Assert.Empty(changeSet.RolesByAssociationType);
        }
    }
}

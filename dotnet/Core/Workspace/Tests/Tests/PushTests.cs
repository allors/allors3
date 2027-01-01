// <copyright file="SaveTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace
{
    using System.Linq;
    using System.Threading.Tasks;
    using Allors.Workspace;
    using Allors.Workspace.Data;
    using Allors.Workspace.Domain;
    using Xunit;
    using Version = Allors.Version;

    public abstract class PushTests : Test
    {
        protected PushTests(Fixture fixture) : base(fixture)
        {
        }

        [Fact]
        public async void PushNewObject()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var newObject = session.Create<C1>();

            var result = await session.PushAsync();
            Assert.False(result.HasErrors);

            foreach (var roleType in this.M.C1.RoleTypes)
            {
                Assert.True(newObject.Strategy.CanRead(roleType));
                Assert.False(newObject.Strategy.ExistRole(roleType));
            }

            foreach (var associationType in this.M.C1.AssociationTypes)
            {
                if (associationType.IsOne)
                {
                    var association = newObject.Strategy.GetCompositeAssociation<IObject>(associationType);
                    Assert.Null(association);
                }
                else
                {
                    var association = newObject.Strategy.GetCompositesAssociation<IObject>(associationType);
                    Assert.Empty(association);
                }
            }
        }

        [Fact]
        public async void PushAndPullNewObject()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var newObject = session.Create<C1>();

            var result = await session.PushAsync();
            Assert.False(result.HasErrors);

            await session.PullAsync(new Pull { Object = newObject });

            foreach (var roleType in this.M.C1.RoleTypes)
            {
                Assert.True(newObject.Strategy.CanRead(roleType));
                Assert.False(newObject.Strategy.ExistRole(roleType));
            }

            foreach (var associationType in this.M.C1.AssociationTypes)
            {
                if (associationType.IsOne)
                {
                    var association = newObject.Strategy.GetCompositeAssociation<IObject>(associationType);
                    Assert.Null(association);
                }
                else
                {
                    var association = newObject.Strategy.GetCompositesAssociation<IObject>(associationType);
                    Assert.Empty(association);
                }
            }
        }

        [Fact]
        public async void PushNewObjectWithChangedRoles()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var newObject = session.Create<C1>();
            newObject.C1AllorsString = "A new object";

            var result = await session.PushAsync();
            Assert.False(result.HasErrors);

            await session.PullAsync(new Pull { Object = newObject });

            Assert.Equal("A new object", newObject.C1AllorsString);
        }

        [Fact]
        public async void PushExistingObjectWithChangedRoles()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull
            {
                Extent = new Filter(this.M.C1)
                {
                    Predicate = new Equals(this.M.C1.Name) { Value = "c1A" }
                }
            };

            var result = await session.PullAsync(pull);
            var c1a = result.GetCollection<C1>()[0];

            c1a.C1AllorsString = "X";

            Assert.Equal("X", c1a.C1AllorsString);

            await session.PushAsync();
            await session.PullAsync(pull);

            Assert.Equal("X", c1a.C1AllorsString);
        }

        [Fact]
        public async void ChangesBeforeCheckpointShouldBePushed()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull
            {
                Extent = new Filter(this.M.C1)
            };

            var result = await session.PullAsync(pull);

            var c1a = result.GetCollection<C1>().First(v => v.Name.Equals("c1A"));

            c1a.C1AllorsString = "X";

            var changeSet = session.Checkpoint();

            Assert.Single(changeSet.AssociationsByRoleType);

            await session.PushAsync();

            var session2 = this.Workspace.CreateSession();

            result = await session2.PullAsync(new Pull { Object = c1a });

            var c1aSession2 = result.GetObject<C1>();

            Assert.Equal("X", c1aSession2.C1AllorsString);

            result = await session.PullAsync(new Pull { Object = c1a });

            var c1aSession1 = result.GetObject<C1>();

            Assert.Equal("X", c1aSession1.C1AllorsString);
        }

        [Fact]
        public async void PushShouldUpdateId()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var person = session.Create<Person>();
            person.FirstName = "Johny";
            person.LastName = "Doey";

            Assert.True(person.Id < 0);

            Assert.False((await session.PushAsync()).HasErrors);

            Assert.True(person.Id > 0);
        }

        [Fact]
        public async Task PushCollectionAfterMemberReceivesDatabaseId()
        {
            await this.Login("administrator");
            var session = this.Workspace.CreateSession();
            var pull = new Pull { Extent = new Filter(this.M.C1) };
            var objects = (await session.PullAsync(pull)).GetCollection<C1>();
            var source = objects.Single(v => v.Name == "c1B");
            var existing = objects.Single(v => v.Name == "c1C");
            var created = session.Create<C1>();

            source.AddC1C1Many2Many(created);
            Assert.False((await session.PushAsync()).HasErrors);
            Assert.False((await session.PullAsync(pull)).HasErrors);

            source.AddC1C1Many2Many(existing);
            Assert.False((await session.PushAsync()).HasErrors);
            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Equal(new[] { source.Id, existing.Id, created.Id }.OrderBy(v => v),
                source.C1C1Many2Manies.Select(v => v.Id).OrderBy(v => v));

            source.C1C1Many2Manies = source.C1C1Many2Manies.ToArray();
            Assert.False(source.Strategy.HasChanges);
        }

        [Fact]
        public async Task PushAssignedCollectionAfterMemberReceivesDatabaseId()
        {
            await this.Login("administrator");
            var session = this.Workspace.CreateSession();
            var pull = new Pull { Extent = new Filter(this.M.C1) };
            var objects = (await session.PullAsync(pull)).GetCollection<C1>();
            var source = objects.Single(v => v.Name == "c1B");
            var existing = objects.Single(v => v.Name == "c1C");
            var created = session.Create<C1>();

            source.AddC1C1Many2Many(created);
            Assert.False((await session.PushAsync()).HasErrors);
            Assert.False((await session.PullAsync(pull)).HasErrors);

            source.C1C1Many2Manies = new[] { source, created, existing };
            Assert.False((await session.PushAsync()).HasErrors);
            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Equal(new[] { source.Id, existing.Id, created.Id }.OrderBy(v => v),
                source.C1C1Many2Manies.Select(v => v.Id).OrderBy(v => v));
        }

        [Fact]
        public async Task CollectionFindsMemberAfterItReceivesDatabaseId()
        {
            await this.Login("administrator");
            var session = this.Workspace.CreateSession();
            var pull = new Pull { Extent = new Filter(this.M.C1) };
            var objects = (await session.PullAsync(pull)).GetCollection<C1>();
            var source = objects.Single(v => v.Name == "c1B");
            var created = session.Create<C1>();

            source.AddC1C1Many2Many(created);
            Assert.False((await session.PushAsync()).HasErrors);
            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Contains(source, created.C1sWhereC1C1Many2Many);

            source.AddC1C1Many2Many(created);
            Assert.False(source.Strategy.HasChanges);

            source.RemoveC1C1Many2Many(created);
            Assert.False((await session.PushAsync()).HasErrors);
            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Equal(new[] { source.Id }, source.C1C1Many2Manies.Select(v => v.Id));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task PushOneToManyMoveAfterMemberReceivesDatabaseId(bool assignCollection)
        {
            await this.Login("administrator");
            var session = this.Workspace.CreateSession();
            var pull = new Pull { Extent = new Filter(this.M.C1) };
            var objects = (await session.PullAsync(pull)).GetCollection<C1>();
            var source = objects.Single(v => v.Name == "c1B");
            var destination = objects.Single(v => v.Name == "c1A");
            var created = session.Create<C1>();

            source.AddC1C1One2Many(created);
            Assert.False((await session.PushAsync()).HasErrors);
            Assert.False((await session.PullAsync(pull)).HasErrors);

            if (assignCollection)
            {
                destination.C1C1One2Manies = new[] { created };
            }
            else
            {
                destination.AddC1C1One2Many(created);
            }

            Assert.Same(source, Assert.Single(source.C1C1One2Manies));
            Assert.Same(destination, created.C1WhereC1C1One2Many);
            Assert.False((await session.PushAsync()).HasErrors);

            var verification = this.Workspace.CreateSession();
            Assert.False((await verification.PullAsync(pull)).HasErrors);
            Assert.Equal(source.Id, Assert.Single(verification.Instantiate<C1>(source.Id).C1C1One2Manies).Id);
            Assert.Equal(created.Id, Assert.Single(verification.Instantiate<C1>(destination.Id).C1C1One2Manies).Id);
        }

        [Fact]
        public async Task PushAfterReset()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var c1a = (await session.PullAsync(pull)).GetCollection<C1>()[0];

            c1a.C1AllorsString = "X";
            c1a.Strategy.Reset();

            var session2 = this.Workspace.CreateSession();
            var c1aSession2 = (await session2.PullAsync(pull)).GetCollection<C1>()[0];
            c1aSession2.C1AllorsString = "Y";
            Assert.False((await session2.PushAsync()).HasErrors);

            Assert.False((await session.PushAsync()).HasErrors);

            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Equal("Y", c1a.C1AllorsString);
        }

        [Fact]
        public async Task PushAfterSessionReset()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var c1a = (await session.PullAsync(pull)).GetCollection<C1>()[0];

            c1a.C1AllorsString = "X";
            session.Reset();

            Assert.False((await session.PushAsync()).HasErrors);
        }

        [Fact]
        public async Task SessionResetPreservesAPushedObject()
        {
            await this.Login("administrator");
            var session = this.Workspace.CreateSession();
            var pull = new Pull { Extent = new Filter(this.M.C1) };
            var c1a = (await session.PullAsync(pull)).GetCollection<C1>().Single(v => v.Name == "c1A");

            c1a.C1AllorsString = "Pushed";
            Assert.False((await session.PushAsync()).HasErrors);

            // The object awaits its pull and has no pending edit, so the reset leaves it as it is.
            session.Reset();
            Assert.Equal("Pushed", c1a.C1AllorsString);
            Assert.False(c1a.CanWriteC1AllorsString);
            Assert.False(session.HasChanges);

            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Equal("Pushed", c1a.C1AllorsString);
            Assert.True(c1a.CanWriteC1AllorsString);
        }

        [Fact]
        public async Task PushLeavesNoPendingEdit()
        {
            await this.Login("administrator");
            var session = this.Workspace.CreateSession();
            var pull = new Pull { Extent = new Filter(this.M.C1) };
            var c1a = (await session.PullAsync(pull)).GetCollection<C1>().Single(v => v.Name == "c1A");
            var roleType = this.M.C1.C1AllorsString;

            c1a.C1AllorsString = "Pushed";
            Assert.True(session.HasChanges);
            Assert.True(c1a.Strategy.HasChanged(roleType));
            Assert.Single(c1a.Strategy.Diff());

            Assert.False((await session.PushAsync()).HasErrors);

            // The session shows the pushed value until the pull brings its record, and no edit waits for a push.
            Assert.Equal("Pushed", c1a.C1AllorsString);
            Assert.False(session.HasChanges);
            Assert.False(c1a.Strategy.HasChanges);
            Assert.False(c1a.Strategy.HasChanged(roleType));
            Assert.Empty(c1a.Strategy.Diff());

            c1a.Strategy.RestoreRole(roleType);
            Assert.Equal("Pushed", c1a.C1AllorsString);

            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Equal("Pushed", c1a.C1AllorsString);
            Assert.False(session.HasChanges);
        }

        [Fact]
        public async Task ResetPreservesAPushedObject()
        {
            await this.Login("administrator");
            var session = this.Workspace.CreateSession();
            var pull = new Pull { Extent = new Filter(this.M.C1) };
            var c1a = (await session.PullAsync(pull)).GetCollection<C1>().Single(v => v.Name == "c1A");
            var created = session.Create<C1>();

            c1a.C1AllorsString = "Pushed";
            created.C1AllorsString = "Created";
            Assert.False((await session.PushAsync()).HasErrors);

            // Neither object has a pending edit, so a reset of one object leaves it as it is.
            c1a.Strategy.Reset();
            created.Strategy.Reset();
            Assert.Equal("Pushed", c1a.C1AllorsString);
            Assert.Equal("Created", created.C1AllorsString);
            Assert.False(c1a.CanWriteC1AllorsString);
            Assert.False(created.CanWriteC1AllorsString);
            Assert.False(session.HasChanges);

            // The next push has nothing to send.
            Assert.False((await session.PushAsync()).HasErrors);

            // The extent holds the created object as well.
            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Equal("Pushed", c1a.C1AllorsString);
            Assert.Equal("Created", created.C1AllorsString);
            Assert.True(c1a.CanWriteC1AllorsString);
            Assert.True(created.CanWriteC1AllorsString);
        }

        [Fact]
        public async Task SessionResetPreservesAPushedObjectReferencedByAPull()
        {
            await this.Login("administrator");
            var session = this.Workspace.CreateSession();
            var pull = new Pull { Extent = new Filter(this.M.C1) };
            var objects = (await session.PullAsync(pull)).GetCollection<C1>();
            var source = objects.Single(v => v.Name == "c1A");
            var target = objects.Single(v => v.Name == "c1B");
            target.C1AllorsString = "Pushed";
            Assert.False((await session.PushAsync()).HasErrors);
            session.Checkpoint();

            var otherSession = this.Workspace.CreateSession();
            var others = (await otherSession.PullAsync(pull)).GetCollection<C1>();
            others.Single(v => v.Id == source.Id).C1C1Many2One = others.Single(v => v.Id == target.Id);
            Assert.False((await otherSession.PushAsync()).HasErrors);

            // Only the source gets a new record. The target still awaits its first pull after the push.
            Assert.False((await session.PullAsync(new Pull { ObjectId = source.Id })).HasErrors);
            Assert.Same(target, source.C1C1Many2One);
            session.Reset();
            Assert.Equal("Pushed", target.C1AllorsString);
            Assert.False(target.CanWriteC1AllorsString);
        }

        [Fact]
        public async Task SessionResetDiscardsTheSameEditTwice()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var c1a = (await session.PullAsync(pull)).GetCollection<C1>()[0];
            var original = c1a.C1AllorsString;

            c1a.C1AllorsString = "X";
            session.Reset();
            Assert.Equal(original, c1a.C1AllorsString);
            Assert.False(session.HasChanges);

            c1a.C1AllorsString = "X";
            session.Reset();
            Assert.Equal(original, c1a.C1AllorsString);
            Assert.False(session.HasChanges);

            Assert.False((await session.PushAsync()).HasErrors);
        }

        [Fact]
        public async Task SessionResetDiscardsAnEditFromBeforeACheckpoint()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var c1a = (await session.PullAsync(pull)).GetCollection<C1>()[0];
            var original = c1a.C1AllorsString;

            c1a.C1AllorsString = "X";
            session.Checkpoint();
            session.Reset();

            Assert.Equal(original, c1a.C1AllorsString);
            Assert.False(session.HasChanges);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task SessionResetDiscardsTheEditsOfANewObject(bool checkpoint)
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();
            var newObject = session.Create<C1>();

            newObject.C1AllorsString = "X";
            if (checkpoint)
            {
                session.Checkpoint();
            }

            session.Reset();
            Assert.Null(newObject.C1AllorsString);
            Assert.False(session.HasChanges);

            newObject.C1AllorsString = "X";
            session.Reset();
            Assert.Null(newObject.C1AllorsString);
            Assert.False(session.HasChanges);

            // The push still sends the new object, without the edits that the resets discarded.
            Assert.False((await session.PushAsync()).HasErrors);

            var session2 = this.Workspace.CreateSession();
            var pushed = (await session2.PullAsync(new Pull { Object = newObject })).GetObject<C1>();
            Assert.NotNull(pushed);
            Assert.Null(pushed.C1AllorsString);
        }

        [Fact]
        public async Task PushAfterResetInChangeHandler()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull { Extent = new Filter(this.M.C1) { Predicate = new Equals(this.M.C1.Name) { Value = "c1A" } } };
            var c1a = (await session.PullAsync(pull)).GetCollection<C1>()[0];

            // The session raises OnChange while it records the edit.
            System.EventHandler reset = (_, _) => c1a.Strategy.Reset();
            session.OnChange += reset;
            c1a.C1AllorsString = "X";
            session.OnChange -= reset;

            Assert.False(session.HasChanges);

            var session2 = this.Workspace.CreateSession();
            var c1aSession2 = (await session2.PullAsync(pull)).GetCollection<C1>()[0];
            c1aSession2.C1AllorsString = "Y";
            Assert.False((await session2.PushAsync()).HasErrors);

            Assert.False((await session.PushAsync()).HasErrors);

            Assert.False((await session.PullAsync(pull)).HasErrors);
            Assert.Equal("Y", c1a.C1AllorsString);
        }

        [Fact]
        public async void PushShouldNotUpdateVersion()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var person = session.Create<Person>();
            person.FirstName = "Johny";
            person.LastName = "Doey";

            Assert.Equal(Version.WorkspaceInitial.Value, person.Strategy.Version);

            Assert.False((await session.PushAsync()).HasErrors);

            Assert.Equal(Version.WorkspaceInitial.Value, person.Strategy.Version);
        }

        [Fact]
        public async void PushShouldDerive()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var person = session.Create<Person>();
            person.FirstName = "Johny";
            person.LastName = "Doey";

            Assert.False((await session.PushAsync()).HasErrors);

            var pull = new Pull
            {
                Object = person
            };

            Assert.False((await session.PullAsync(pull)).HasErrors);

            Assert.Equal("Johny Doey", person.DomainFullName);
        }

        [Fact]
        public async void PushTwice()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var c1x = session.Create<C1>();
            var c1y = session.Create<C1>();
            c1x.C1C1Many2One = c1y;

            var pushResult = await session.PushAsync();
            Assert.False(pushResult.HasErrors);

            pushResult = await session.PushAsync();
            Assert.False(pushResult.HasErrors);
        }
    }
}

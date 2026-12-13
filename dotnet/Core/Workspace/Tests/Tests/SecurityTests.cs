// <copyright file="Many2OneTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests.Workspace
{
    using System.Linq;
    using System.Threading.Tasks;
    using Allors;
    using Allors.Workspace.Data;
    using Allors.Workspace.Domain;
    using Xunit;

    public abstract class SecurityTests : Test
    {
        protected SecurityTests(Fixture fixture) : base(fixture)
        {
        }

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
            await this.Login("administrator");
        }

        [Fact]
        public async void WithGrant()
        {
            await this.Login("administrator");

            var session = this.Workspace.CreateSession();

            var pull = new Pull
            {
                Extent = new Filter(this.M.C1)
            };

            var result = await session.PullAsync(pull);

            var c1s = result.GetCollection<C1>("C1s");
            foreach (var c1 in result.GetCollection<C1>())
            {
                foreach (var roleType in this.M.C1.DatabaseOriginRoleTypes)
                {
                    Assert.True(c1.Strategy.CanRead(roleType));
                    Assert.True(c1.Strategy.CanWrite(roleType));
                }
            }
        }

        [Fact]
        public async void WithoutAccessControl()
        {
            await this.Login("noacl");

            var session = this.Workspace.CreateSession();

            var pull = new Pull
            {
                Extent = new Filter(this.M.C1)
            };

            var result = await session.PullAsync(pull);

            foreach (var c1 in result.GetCollection<C1>())
            {
                foreach (var roleType in this.M.C1.DatabaseOriginRoleTypes)
                {
                    if (roleType.Origin == Origin.Database)
                    {
                        Assert.False(c1.Strategy.CanRead(roleType));
                        Assert.False(c1.Strategy.CanWrite(roleType));
                    }
                    else
                    {
                        Assert.True(c1.Strategy.CanRead(roleType));
                        Assert.True(c1.Strategy.CanWrite(roleType));
                    }
                }
            }
        }

        [Fact]
        public async void WithoutPermissions()
        {
            await this.Login("noperm");

            var session = this.Workspace.CreateSession();

            var pull = new Pull
            {
                Extent = new Filter(this.M.C1)
            };

            var result = await session.PullAsync(pull);

            foreach (var c1 in result.GetCollection<C1>())
            {
                foreach (var roleType in this.M.C1.DatabaseOriginRoleTypes)
                {
                    if (roleType.Origin == Origin.Database)
                    {
                        Assert.False(c1.Strategy.CanRead(roleType));
                        Assert.False(c1.Strategy.CanWrite(roleType));
                    }
                    else
                    {
                        Assert.True(c1.Strategy.CanRead(roleType));
                        Assert.True(c1.Strategy.CanWrite(roleType));
                    }
                }
            }
        }

        [Fact]
        public async void AssociationWithoutPermissions()
        {
            // c2C is the one-to-one role of c1C, and the many-to-one role of c1C and c1D.
            long c2Id;

            Pull Include() => new Pull
            {
                ObjectId = c2Id,
                Results = new[]
                {
                    new Result { Include = new[] { new Node(this.M.C2.C1WhereC1C2One2One), new Node(this.M.C2.C1sWhereC1C2Many2One) } },
                },
            };

            Pull Select() => new Pull
            {
                ObjectId = c2Id,
                Results = new[] { new Result { Name = "Associated", Select = new Select(this.M.C2.C1WhereC1C2One2One) } },
            };

            // A user who may read the roles gets the associated objects.
            {
                await this.Login("administrator");

                var session = this.Workspace.CreateSession();
                c2Id = (await session.PullObject<C2>(Names.c2C)).Id;

                session = this.Workspace.CreateSession();
                await session.PullAsync(Include());
                Assert.Equal(new[] { Names.c1C, Names.c1D }, session.Instantiate<C1>().Select(v => v.Name).OrderBy(v => v));

                session = this.Workspace.CreateSession();
                var result = await session.PullAsync(Select());
                Assert.Equal(Names.c1C, result.GetObject<C1>("Associated").Name);
            }

            // A user who may read no role gets the object itself and nothing along its associations.
            {
                await this.Login("noacl");

                var session = this.Workspace.CreateSession();
                await session.PullAsync(Include());
                Assert.NotNull(session.Instantiate<C2>(c2Id));
                Assert.Empty(session.Instantiate<C1>());

                session = this.Workspace.CreateSession();
                var result = await session.PullAsync(Select());
                Assert.Empty(result.Objects);
                Assert.Empty(session.Instantiate<C1>());
            }
        }

        [Fact]
        public async void DeniedPermissions()
        {
            var session = this.Workspace.CreateSession();

            var result = await session.PullAsync(new Pull { Extent = new Filter(this.M.Denied) });

            var denieds = result.GetCollection<Denied>();

            Assert.NotEmpty(denieds);

            foreach (var denied in denieds)
            {
                // The first revocation denies the write.
                Assert.True(denied.CanReadDefaultWorkspaceProperty);
                Assert.False(denied.CanWriteDefaultWorkspaceProperty);
                Assert.Equal("DefaultWorkspaceProp", denied.DefaultWorkspaceProperty);

                // The second revocation denies the read, the write and the execute.
                Assert.False(denied.CanReadDefaultWorkspaceUnreadableProperty);
                Assert.False(denied.CanWriteDefaultWorkspaceUnreadableProperty);
                Assert.Null(denied.DefaultWorkspaceUnreadableProperty);

                Assert.False(denied.CanExecuteDefaultWorkspaceMethod);
            }
        }
    }
}

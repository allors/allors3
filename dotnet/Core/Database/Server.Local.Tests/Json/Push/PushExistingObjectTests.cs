// <copyright file="PushTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Tests
{
    using System.Threading;
    using Allors;
    using Allors.Database.Domain;
    using Allors.Database.Protocol.Json;
    using Allors.Protocol.Json.Api.Push;
    using Allors.Protocol.Json.Api.Sync;
    using Xunit;

    public class PushExistingObjectTests : ApiTest, IClassFixture<Fixture>
    {
        private WorkspaceXObject1 x1;
        private long x1Version;

        private WorkspaceYObject1 y1;
        private long y1Version;

        private WorkspaceNoneObject1 none1;
        private long none1Version;

        public PushExistingObjectTests(Fixture fixture) : base(fixture)
        {
            this.x1 = new WorkspaceXObject1Builder(this.Transaction).Build();
            this.y1 = new WorkspaceYObject1Builder(this.Transaction).Build();
            this.none1 = new WorkspaceNoneObject1Builder(this.Transaction).Build();

            this.x1Version = this.x1.Strategy.ObjectVersion;
            this.y1Version = this.y1.Strategy.ObjectVersion;
            this.none1Version = this.none1.Strategy.ObjectVersion;

            this.Transaction.Commit();
        }

        [Fact]
        public void WorkspaceX1ObjectInWorkspaceX()
        {
            this.SetUser("jane@example.com");

            var pushRequest = new PushRequest
            {
                o = new[]
                {
                    new PushRequestObject
                    {
                        d = this.x1.Id,
                        v = this.x1.Strategy.ObjectVersion,
                        r = new []
                        {
                            new PushRequestRole
                            {
                                t = this.M.WorkspaceXObject1.WorkspaceXString.RelationType.Tag,
                                u = "x string"
                            },
                        }
                    },
                }
            };

            var api = new Api(this.Transaction, "X", CancellationToken.None);
            var pushResponse = api.Push(pushRequest);

            this.Transaction.Rollback();

            Assert.NotEqual(this.x1.Strategy.ObjectVersion, this.x1Version);
            Assert.Equal("x string", this.x1.WorkspaceXString);
        }


        [Fact]
        public void WorkspaceX1ObjectInWorkspaceY()
        {
            this.SetUser("jane@example.com");

            var pushRequest = new PushRequest
            {
                o = new[]
                {
                    new PushRequestObject
                    {
                        d = this.x1.Id,
                        v = this.x1.Strategy.ObjectVersion,
                        r = new []
                        {
                            new PushRequestRole
                            {
                                t = this.M.WorkspaceXObject1.WorkspaceXString.RelationType.Tag,
                                u = "x string"
                            },
                        }
                    },
                }
            };

            var api = new Api(this.Transaction, "Y", CancellationToken.None);
            var pushResponse = api.Push(pushRequest);

            this.Transaction.Rollback();

            Assert.Equal(this.x1.Strategy.ObjectVersion, this.x1Version);
            Assert.Null(this.x1.WorkspaceXString);
        }

        // A binary role is a string in Base64 in a request and in a response, and a blob in the database.
        [Fact]
        public void BinaryRole()
        {
            this.SetUser("jane@example.com");

            var c1 = new C1Builder(this.Transaction).Build();
            this.Transaction.Commit();

            var pushRequest = new PushRequest
            {
                o = new[]
                {
                    new PushRequestObject
                    {
                        d = c1.Id,
                        v = c1.Strategy.ObjectVersion,
                        r = new []
                        {
                            new PushRequestRole
                            {
                                t = this.M.C1.C1AllorsBinary.RelationType.Tag,
                                u = "AQI="
                            },
                        }
                    },
                }
            };

            var api = new Api(this.Transaction, "Default", CancellationToken.None);
            var pushResponse = api.Push(pushRequest);

            this.Transaction.Rollback();

            Assert.False(pushResponse.HasErrors);
            Assert.Equal(new Blob(new byte[] { 1, 2 }), c1.C1AllorsBinary);

            var syncResponse = api.Sync(new SyncRequest { o = new[] { c1.Id } });

            Assert.Equal("AQI=", Assert.Single(syncResponse.o).GetRole(this.M.C1.C1AllorsBinary).v);
        }
    }
}

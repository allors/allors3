// <copyright file="FilterTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>
// <summary>
//   Defines the ApplicationTests type.
// </summary>

namespace Allors.Database.Domain.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Meta;
    using Xunit;

    public class MetaBuilderTests
    {
        [Fact]
        public void Build()
        {
            var metaBuilder = new MetaBuilder();
            var meta = metaBuilder.Build();

            Assert.True(meta.User.NormalizedUserName.IsUnique);
        }

        // A dictionary or a set with types of the model as its keys asks a key at every lookup whether it
        // equals another one. An answer that puts the id of the other one in a box allocates 32 bytes for
        // each question, which adds up where the lookups are many, as in the extents of the adapters.
        [Fact]
        public void ComparingTypesOfTheModelDoesNotAllocate()
        {
            var meta = new MetaBuilder().Build();

            var kinds = new Dictionary<string, object[]>
            {
                ["domain"] = meta.Domains.Take(2).ToArray<object>(),
                ["inheritance"] = meta.Inheritances.Take(2).ToArray<object>(),
                ["unit"] = meta.Units.Take(2).ToArray<object>(),
                ["composite"] = meta.Composites.Take(2).ToArray<object>(),
                ["relation type"] = meta.RelationTypes.Take(2).ToArray<object>(),
                ["association type"] = meta.RelationTypes.Take(2).Select(v => v.AssociationType).ToArray<object>(),
                ["role type"] = meta.RelationTypes.Take(2).Select(v => v.RoleType).ToArray<object>(),
                ["method type"] = meta.MethodTypes.Take(2).ToArray<object>(),
            };

            var allocating = new List<string>();

            foreach (var kind in kinds)
            {
                Assert.NotEmpty(kind.Value);

                // With itself and with another one of its kind.
                var allocated = kind.Value.SelectMany(left => kind.Value.Select(right => Allocated(left, right))).Max();
                if (allocated != 0)
                {
                    allocating.Add($"{kind.Key}: {allocated} bytes in 1,000 comparisons");
                }
            }

            Assert.True(allocating.Count == 0, string.Join("; ", allocating));
        }

        // A composite keeps its supertypes, its subtypes, its association types and its role types in
        // sets, and answers whether it has one with a lookup in such a set. An answer that walks the set
        // takes longer as the set grows, and allocates the enumerator that it walks with for each
        // question, which adds up where the questions are many, as in the predicates of the adapters.
        [Fact]
        public void LookingUpATypeOfACompositeDoesNotAllocate()
        {
            var meta = new MetaBuilder().Build();

            var user = meta.User;
            var person = meta.Person;
            var organisation = meta.Organisation;
            var lastName = person.LastName;
            var employer = organisation.Employees.AssociationType;

            var lookups = new Dictionary<string, (Func<bool> Lookup, bool Answer)>
            {
                ["a supertype"] = (() => person.ExistSupertype(user), true),
                ["an interface that is no supertype"] = (() => organisation.ExistSupertype(user), false),
                ["an association type"] = (() => person.ExistAssociationType(employer), true),
                ["an association type of another class"] = (() => organisation.ExistAssociationType(employer), false),
                ["a role type"] = (() => person.ExistRoleType(lastName), true),
                ["a role type of another class"] = (() => organisation.ExistRoleType(lastName), false),
                ["a subtype"] = (() => user.IsAssignableFrom(person), true),
                ["a class that is no subtype"] = (() => user.IsAssignableFrom(organisation), false),
            };

            var allocating = new List<string>();

            foreach (var lookup in lookups)
            {
                Assert.True(lookup.Value.Lookup() == lookup.Value.Answer, lookup.Key);

                var allocated = Allocated(lookup.Value.Lookup);
                if (allocated != 0)
                {
                    allocating.Add($"{lookup.Key}: {allocated} bytes in 1,000 lookups");
                }
            }

            Assert.True(allocating.Count == 0, string.Join("; ", allocating));
        }

        private static long Allocated(object left, object right)
        {
            left.Equals(right);

            var before = GC.GetAllocatedBytesForCurrentThread();

            for (var i = 0; i < 1000; i++)
            {
                left.Equals(right);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        private static long Allocated(Func<bool> lookup)
        {
            lookup();

            var before = GC.GetAllocatedBytesForCurrentThread();

            for (var i = 0; i < 1000; i++)
            {
                lookup();
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }
}

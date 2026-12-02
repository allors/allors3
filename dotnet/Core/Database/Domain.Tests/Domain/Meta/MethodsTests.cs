// <copyright file="MethodsTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>
// <summary>
//   Defines the PersonTests type.
// </summary>

namespace Allors.Database.Domain.Tests
{
    using System;
    using System.Collections.Concurrent;
    using System.Linq;
    using System.Threading;
    using Meta;
    using Xunit;
    using User = Domain.User;

    public class MethodsTests : DomainTest, IClassFixture<Fixture>
    {
        public MethodsTests(Fixture fixture) : base(fixture) { }

        [Fact]
        public void ClassMethod()
        {
            var c1 = new C1Builder(this.Transaction).Build();

            var classMethod = c1.ClassMethod();

            Assert.Equal("C1CustomC1Core", classMethod.Value);
        }

        [Fact]
        public void InterfaceMethod()
        {
            var c1 = new C1Builder(this.Transaction)
                .Build();

            var interfaceMethod = c1.InterfaceMethod();

            Assert.Equal("I1CustomI1CoreC1CustomC1Core", interfaceMethod.Value);
        }

        [Fact]
        public void SuperinterfaceMethod()
        {
            var c1 = new C1Builder(this.Transaction)
                .Build();

            var interfaceMethod = c1.SuperinterfaceMethod();

            Assert.Equal("S1CustomS1CoreI1CustomI1CoreC1CustomC1Core", interfaceMethod.Value);
        }

        [Fact]
        public void MethodWithResults()
        {
            var c1 = new C1Builder(this.Transaction).Build();

            var method = c1.Sum(
                m =>
                {
                    m.A = 1;
                    m.B = 2;
                });

            Assert.Equal(3, method.Result);
        }

        [Fact]
        public void CallMethodTwice()
        {
            var c1 = new C1Builder(this.Transaction)
                .Build();

            var classMethod = c1.ClassMethod();

            var exceptionThrown = false;
            try
            {
                classMethod.Execute();
            }
            catch
            {
                exceptionThrown = true;
            }

            Assert.True(exceptionThrown);
        }

        [Fact]
        public void FirstCallsOnSeveralThreads()
        {
            // The parts of a method are compiled at its first call, once for a meta population. When
            // several threads make the first calls at once, each call gets the parts that one thread gets.
            // A cache that is not safe for several threads fails for a few meta populations in a hundred,
            // hence their number.
            const int Populations = 150;
            const int Threads = 8;

            static MetaPopulation NewMetaPopulation()
            {
                var metaPopulation = new MetaBuilder().Build();
                _ = new ObjectFactory(metaPopulation, typeof(User));
                return metaPopulation;
            }

            static int PartCount(Action<object, object>[] actions)
            {
                Assert.All(actions, Assert.NotNull);
                return actions.Length;
            }

            static (string Class, string Method, int Parts)[] Parts(MetaPopulation metaPopulation) =>
                (from @class in metaPopulation.Classes
                 from methodType in @class.MethodTypes
                 select (@class.Name, methodType.Name, PartCount(@class.Actions(methodType)))).ToArray();

            var expected = Parts(NewMetaPopulation());

            for (var i = 0; i < Populations; i++)
            {
                var metaPopulation = NewMetaPopulation();
                var errors = new ConcurrentQueue<Exception>();

                using var start = new Barrier(Threads);
                var threads = Enumerable.Range(0, Threads).Select(_ => new Thread(() =>
                {
                    start.SignalAndWait();

                    try
                    {
                        Assert.Equal(expected, Parts(metaPopulation));
                    }
                    catch (Exception e)
                    {
                        errors.Enqueue(e);
                    }
                })).ToArray();

                foreach (var thread in threads)
                {
                    thread.Start();
                }

                foreach (var thread in threads)
                {
                    thread.Join();
                }

                Assert.Empty(errors);
                Assert.Equal(expected, Parts(metaPopulation));
            }
        }
    }
}

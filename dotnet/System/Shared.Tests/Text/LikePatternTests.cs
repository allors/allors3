// <copyright file="LikePatternTests.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Text
{
    using System;
    using Xunit;

    public class LikePatternTests
    {
        [Fact]
        public void EscapePutsABackslashBeforeWhatAPatternReads()
        {
            Assert.Equal(@"100\%", LikePattern.Escape("100%"));
            Assert.Equal(@"a\_b", LikePattern.Escape("a_b"));
            Assert.Equal(@"a\\b", LikePattern.Escape(@"a\b"));
            Assert.Equal(@"\\\%\_\\", LikePattern.Escape(@"\%_\"));
        }

        [Fact]
        public void EscapeLeavesOtherTextAsItIs()
        {
            Assert.Equal(string.Empty, LikePattern.Escape(string.Empty));
            Assert.Equal("[abc] a.b*c?\n", LikePattern.Escape("[abc] a.b*c?\n"));
        }

        [Fact]
        public void EscapeRefusesNull() => Assert.Throws<ArgumentNullException>(() => LikePattern.Escape(null!));
    }
}

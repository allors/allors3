// <copyright file="LikePattern.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors
{
    using System;

    /// <summary>
    /// The pattern of a like predicate, in an extent and in a pull. <c>%</c> stands for any run of characters and
    /// <c>_</c> for one character. A backslash makes the character after it stand for itself, and a backslash at the
    /// end of the pattern stands for itself.
    /// </summary>
    public static class LikePattern
    {
        /// <summary>
        /// Gives the pattern that matches the text itself: the text with a backslash before every backslash,
        /// <c>%</c> and <c>_</c>. Use it for text that a user typed, and put <c>%</c> around the result to find the
        /// text anywhere in a value.
        /// </summary>
        /// <param name="text">The text to match.</param>
        /// <returns>The pattern.</returns>
        public static string Escape(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            return text.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
        }
    }
}

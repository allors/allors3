// <copyright file="RoleLikePattern.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters
{
    using System.Text;
    using System.Text.RegularExpressions;

    /// <summary>
    /// Reads the pattern of <see cref="ICompositePredicate.AddLike"/> for the adapters, so that they all match the
    /// same values. <c>%</c> stands for any run of characters and <c>_</c> for one character. A backslash makes the
    /// character after it stand for itself, and a backslash at the end of the pattern stands for itself. Every other
    /// character stands for itself, a line feed included.
    /// </summary>
    public static class RoleLikePattern
    {
        private const char Escape = '\\';
        private const char AnyRun = '%';
        private const char AnyOne = '_';

        /// <summary>
        /// Gives the regular expression that matches the values that the pattern matches.
        /// </summary>
        /// <param name="like">The pattern.</param>
        /// <returns>The regular expression.</returns>
        public static Regex ToRegex(string like)
        {
            var regex = new StringBuilder(@"\A");
            for (var i = 0; i < like.Length; i++)
            {
                var character = like[i];
                switch (character)
                {
                    case AnyRun:
                        regex.Append(".*");
                        break;

                    case AnyOne:
                        regex.Append('.');
                        break;

                    default:
                        if (character == Escape && i + 1 < like.Length)
                        {
                            character = like[++i];
                        }

                        regex.Append(Regex.Escape(character.ToString()));
                        break;
                }
            }

            // Singleline lets the dot stand for a line feed as well, and \z ends the match at the very end of the
            // value, where $ would also end it before a last line feed.
            return new Regex(regex.Append(@"\z").ToString(), RegexOptions.Singleline);
        }

        /// <summary>
        /// Gives the pattern for the LIKE of a database that takes the backslash as its escape character.
        /// </summary>
        /// <param name="like">The pattern.</param>
        /// <param name="reserved">
        /// The characters that the LIKE of the database gives a meaning, the backslash not counted.
        /// </param>
        /// <returns>The pattern for the database.</returns>
        public static string ToSql(string like, string reserved)
        {
            var sql = new StringBuilder(like.Length);
            for (var i = 0; i < like.Length; i++)
            {
                var character = like[i];
                if (character is AnyRun or AnyOne)
                {
                    sql.Append(character);
                    continue;
                }

                if (character == Escape && i + 1 < like.Length)
                {
                    character = like[++i];
                }

                if (character == Escape || reserved.Contains(character))
                {
                    sql.Append(Escape);
                }

                sql.Append(character);
            }

            return sql.ToString();
        }
    }
}

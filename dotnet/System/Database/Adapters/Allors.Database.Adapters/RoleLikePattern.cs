// <copyright file="RoleLikePattern.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters
{
    using System.Text;

    /// <summary>
    /// Reads the pattern of <see cref="ICompositePredicate.AddLike"/> for the adapters, so that they all match the
    /// same values. <c>%</c> stands for any run of characters and <c>_</c> for one character. A backslash makes the
    /// character after it stand for itself, and a backslash at the end of the pattern stands for itself. Every other
    /// character stands for itself, a line feed included.
    /// </summary>
    public sealed class RoleLikePattern
    {
        private const char Escape = '\\';
        private const char AnyRun = '%';
        private const char AnyOne = '_';

        private readonly string like;
        private readonly int minimumLength;
        private readonly int afterLastRun;

        public RoleLikePattern(string like)
        {
            this.like = like;
            var index = 0;
            while (index < like.Length)
            {
                var (character, wildcard) = Read(like, ref index);
                if (wildcard && character == AnyRun)
                {
                    this.afterLastRun = index;
                }
                else
                {
                    ++this.minimumLength;
                }
            }
        }

        /// <summary>
        /// Matches the whole value. Once a later % is reached, it can absorb any extra characters
        /// that an earlier % could have taken. Only the most recent % needs to be retried.
        /// </summary>
        public bool IsMatch(string value)
        {
            var extra = value.Length - this.minimumLength;
            if (extra < 0)
            {
                return false;
            }

            var position = 0;
            var index = 0;
            var afterRun = -1;
            var endOfRun = 0;
            while (index < this.like.Length)
            {
                var (character, wildcard) = Read(this.like, ref index);
                if (wildcard && character == AnyRun)
                {
                    // The suffix after the last % has a fixed length. Align it with the end of the value.
                    if (index == this.afterLastRun)
                    {
                        position += extra;
                        extra = 0;
                    }
                    else
                    {
                        afterRun = index;
                        endOfRun = position;
                    }

                    continue;
                }

                if (wildcard || character == value[position])
                {
                    ++position;
                    continue;
                }

                if (afterRun < 0 || extra == 0)
                {
                    return false;
                }

                --extra;
                index = afterRun;
                position = ++endOfRun;
            }

            return position == value.Length;
        }

        public static bool TryGetLiteral(string like, out string literal)
        {
            var text = new StringBuilder(like.Length);
            var index = 0;
            while (index < like.Length)
            {
                var (character, wildcard) = Read(like, ref index);
                if (wildcard)
                {
                    literal = null;
                    return false;
                }

                text.Append(character);
            }

            literal = text.ToString();
            return true;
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
            var index = 0;
            while (index < like.Length)
            {
                var (character, wildcard) = Read(like, ref index);
                if (!wildcard && (character == Escape || reserved.Contains(character)))
                {
                    sql.Append(Escape);
                }

                sql.Append(character);
            }

            return sql.ToString();
        }

        private static (char Character, bool Wildcard) Read(string like, ref int index)
        {
            var character = like[index++];
            return character == Escape && index < like.Length
                ? (like[index++], false)
                : (character, character is AnyRun or AnyOne);
        }
    }
}

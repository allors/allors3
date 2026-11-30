// <copyright file="SchemaTableColumn.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql.Npgsql
{
    public class SchemaTableColumn
    {
        public SchemaTableColumn(SchemaTable table, string name, string dataType, int? characterMaximumLength, int? numericPrecision, int? numericScale)
        {
            this.Table = table;
            this.Name = name;
            this.LowercaseName = name.ToLowerInvariant();
            this.DataType = dataType;
            this.CharacterMaximumLength = characterMaximumLength;
            this.NumericPrecision = numericPrecision;
            this.NumericScale = numericScale;
        }

        public SchemaTable Table { get; }

        public string Name { get; }

        internal int PrimaryKeyOrdinal { get; init; }

        internal bool IsNotNull { get; init; }

        internal bool HasDefault { get; init; }

        internal bool IsGenerated { get; init; }

        internal bool IsIdentity { get; init; }

        // The numbers of an identity column: the first, the step between two, and whether they start again after the
        // last.
        internal long IdentityStart { get; init; }

        internal long IdentityIncrement { get; init; }

        internal bool IdentityCycles { get; init; }

        public string LowercaseName { get; }

        public string DataType { get; }

        public string SqlType
        {
            get
            {
                switch (this.DataType)
                {
                    case "varchar":
                    case "character varying":
                        return $"varchar({this.CharacterMaximumLength})";

                    case "int4":
                        return "integer";

                    case "numeric":
                        return "numeric(" + this.NumericPrecision + "," + this.NumericScale + ")";

                    case "timestamp without time zone":
                        return "timestamp";

                    default:
                        return this.DataType;
                }
            }
        }

        public int? CharacterMaximumLength { get; }

        public int? NumericPrecision { get; }

        public int? NumericScale { get; }

        public override string ToString() => this.Name;
    }
}

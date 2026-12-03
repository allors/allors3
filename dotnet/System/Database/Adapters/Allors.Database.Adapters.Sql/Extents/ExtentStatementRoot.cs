// <copyright file="ExtentStatementRoot.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Text;

    using Meta;

    internal class ExtentStatementRoot : ExtentStatement
    {
        // The most objects whose ids a statement holds itself. Measured on SQL Server, a parameter is slower for up
        // to about 100 objects and faster from about 150. PostgreSQL is as fast with either for a short list.
        private const int MaxObjectsInStatement = 256;

        private readonly Dictionary<object, string> paramNameByParamValue;
        private readonly StringBuilder sql;
        private int aliasIndex;
        private ICommand command;
        private Dictionary<IEnumerable<IObject>, string> parameterByObjects;
        private int parameterIndex;

        internal ExtentStatementRoot(SqlExtent extent) : base(extent)
        {
            this.parameterIndex = 0;
            this.aliasIndex = 0;
            this.sql = new StringBuilder();
            this.paramNameByParamValue = new Dictionary<object, string>();
        }

        internal override bool IsRoot => true;

        public override string ToString() => this.sql.ToString();

        internal override string AddParameter(object obj)
        {
            if (!this.paramNameByParamValue.ContainsKey(obj))
            {
                var param = string.Format(this.Extent.Transaction.Database.Mapping.ParamInvocationFormat, "p" + this.parameterIndex++);
                this.paramNameByParamValue[obj] = param;
                return param;
            }

            return this.paramNameByParamValue[obj];
        }

        internal override string ContainedIn(string column, IEnumerable<IObject> objects, bool inRelationTest)
        {
            // A test over a relation table can have a format of its own, which takes a list of any length.
            var relationFormat = inRelationTest ? this.Mapping.ContainedInObjectTableOfRelationFormat : null;
            var format = relationFormat ?? this.Mapping.ContainedInObjectTableFormat;

            // An extent over an interface renders the same predicate for each class in its UNION.
            if (this.parameterByObjects == null || !this.parameterByObjects.TryGetValue(objects, out var param))
            {
                var objectIds = objects.Select(v => v.Id).ToArray();
                if (format == null || (relationFormat == null && objectIds.Length <= MaxObjectsInStatement))
                {
                    // No object has the id 0, which keeps a list without objects valid.
                    return column + " IN (0" + string.Concat(objectIds.Select(v => "," + v)) + ")";
                }

                param = this.AddParameter(objectIds);
                this.parameterByObjects ??= new Dictionary<IEnumerable<IObject>, string>(ReferenceEqualityComparer.Instance);
                this.parameterByObjects.Add(objects, param);
            }

            return string.Format(format, column, param);
        }

        internal override void Append(string part) => this.sql.Append(part);

        internal override string CreateAlias() => "alias" + this.aliasIndex++;

        internal override ExtentStatement CreateChild(SqlExtent extent, IAssociationType association) => new ExtentStatementChild(this, extent, association);

        internal override ExtentStatement CreateChild(SqlExtent extent, IRoleType role) => new ExtentStatementChild(this, extent, role);

        internal ICommand CreateDbCommand(string alias)
        {
            if (this.sql.Length == 0)
            {
                return null;
            }

            if (this.Sorter != null)
            {
                if (alias == null)
                {
                    this.Sorter.BuildOrder(this);
                }
                else
                {
                    this.Sorter.BuildOrder(this, alias);
                }
            }

            if (this.parameterByObjects != null)
            {
                this.sql.Append(this.Mapping.ObjectTableStatementSuffix);
            }

            this.command = this.Transaction.Connection.CreateCommand();
            this.command.CommandText = this.sql.ToString();

            foreach (var paramNameByParamValuePair in this.paramNameByParamValue)
            {
                var paramName = paramNameByParamValuePair.Value;
                var paramValue = paramNameByParamValuePair.Key;

                this.command.AddInParameter(paramName, paramValue is IObject @object ? @object.Strategy.ObjectId : paramValue);
            }

            return this.command;
        }
    }
}

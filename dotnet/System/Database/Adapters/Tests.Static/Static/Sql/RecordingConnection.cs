// <copyright file="RecordingConnection.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Adapters.Sql
{
    using System.Collections.Generic;
    using System.Data;
    using Meta;

    internal sealed class RecordingConnection : IConnection
    {
        private readonly IConnection connection;

        public RecordingConnection(IConnection connection) => this.connection = connection;

        public List<string> ExecutedCommands { get; } = new List<string>();

        public ICommand CreateCommand() => new RecordingCommand(this.connection.CreateCommand(), this.ExecutedCommands);

        public void Commit() => this.connection.Commit();

        public void Rollback() => this.connection.Rollback();

        private sealed class RecordingCommand : ICommand
        {
            private readonly ICommand command;
            private readonly List<string> executedCommands;

            public RecordingCommand(ICommand command, List<string> executedCommands)
            {
                this.command = command;
                this.executedCommands = executedCommands;
            }

            public CommandType CommandType
            {
                get => this.command.CommandType;
                set => this.command.CommandType = value;
            }

            public string CommandText
            {
                get => this.command.CommandText;
                set => this.command.CommandText = value;
            }

            public void AddInParameter(string parameterName, object value) => this.command.AddInParameter(parameterName, value);

            public void ObjectParameter(long objectId) => this.command.ObjectParameter(objectId);

            public void AddTypeParameter(IClass @class) => this.command.AddTypeParameter(@class);

            public void AddCountParameter(int count) => this.command.AddCountParameter(count);

            public void AddUnitRoleParameter(IRoleType roleType, object unit) => this.command.AddUnitRoleParameter(roleType, unit);

            public void AddCompositeRoleParameter(long objectId) => this.command.AddCompositeRoleParameter(objectId);

            public void AddAssociationParameter(long objectId) => this.command.AddAssociationParameter(objectId);

            public void AddCompositesRoleTableParameter(IEnumerable<long> objectIds) => this.command.AddCompositesRoleTableParameter(objectIds);

            public void ObjectTableParameter(IEnumerable<long> objectIds) => this.command.ObjectTableParameter(objectIds);

            public void UnitTableParameter(IRoleType roleType, IEnumerable<UnitRelation> relations) => this.command.UnitTableParameter(roleType, relations);

            public void AddCompositeRoleTableParameter(IEnumerable<CompositeRelation> relations) => this.command.AddCompositeRoleTableParameter(relations);

            public object ExecuteScalar()
            {
                this.executedCommands.Add(this.command.CommandText);
                return this.command.ExecuteScalar();
            }

            public void ExecuteNonQuery()
            {
                this.executedCommands.Add(this.command.CommandText);
                this.command.ExecuteNonQuery();
            }

            public IReader ExecuteReader()
            {
                this.executedCommands.Add(this.command.CommandText);
                return this.command.ExecuteReader();
            }

            public object GetValue(IReader reader, string tag, int i) => this.command.GetValue(reader, tag, i);

            public void Dispose() => this.command.Dispose();
        }
    }
}

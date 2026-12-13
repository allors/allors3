// <copyright file="InvalidRequestException.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Protocol.Json
{
    using System;

    /// <summary>
    /// A request that is refused for what it asks, whatever the data: a tag that names nothing or something of another
    /// kind, an object type outside the workspace, or a predicate that a pull does not take.
    /// The message depends only on the request and the model, so the client may see it.
    /// </summary>
    public class InvalidRequestException : Exception
    {
        public InvalidRequestException(string message) : base(message)
        {
        }

        internal static InvalidRequestException ParameterisedExists() =>
            new InvalidRequestException("The Exists predicate of a pull takes no parameter: name its role or association instead.");
    }
}

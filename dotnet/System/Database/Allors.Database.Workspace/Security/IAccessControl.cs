// <copyright file="AccessControlListFactory.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Security
{
    using Meta;

    public interface IAccessControl
    {
        IAccessControlList this[IObject @object]
        {
            get;
        }

        /// <summary>
        /// Whether a mask can hide an object of the class: the workspace has a mask for the class.
        /// </summary>
        bool HasMask(IClass @class);

        /// <summary>
        /// Whether the object's access control list is already available without reading its security roles.
        /// </summary>
        bool HasCachedAccessControlList(IObject @object) => false;
    }
}

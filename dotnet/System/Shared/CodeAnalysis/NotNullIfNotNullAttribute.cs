// <copyright file="NotNullIfNotNullAttribute.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace System.Diagnostics.CodeAnalysis
{
    /// <summary>
    /// Says that the return value is not <c>null</c> when the named parameter is not <c>null</c>. .NET Standard 2.0
    /// lacks this attribute. The compiler knows it by its name, also when it reads this assembly as a reference.
    /// </summary>
    [AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property | AttributeTargets.ReturnValue, AllowMultiple = true, Inherited = false)]
    internal sealed class NotNullIfNotNullAttribute : Attribute
    {
        public NotNullIfNotNullAttribute(string parameterName) => this.ParameterName = parameterName;

        public string ParameterName { get; }
    }
}

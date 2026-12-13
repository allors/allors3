// <copyright file="FromJsonVisitor.cs" company="Allors bv">
// Copyright (c) Allors bv. All rights reserved.
// Licensed under the LGPL license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Allors.Database.Protocol.Json
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Xml;
    using Allors.Protocol.Json.Data;
    using Meta;
    using Extent = Data.Extent;
    using Node = Data.Node;
    using Pull = Data.Pull;
    using Result = Data.Result;
    using Select = Data.Select;
    using Sort = Data.Sort;
    using Procedure = Data.Procedure;

    public class FromJsonVisitor : Allors.Protocol.Json.Data.IVisitor
    {
        private readonly FromJson fromJson;
        private Pull readingPull;
        private Action<Data.IPredicate> replacePredicate;

        private readonly Stack<Data.IExtent> extents;
        private readonly Stack<Data.IPredicate> predicates;
        private readonly Stack<Result> results;
        private readonly Stack<Select> selects;
        private readonly Stack<Node> nodes;
        private readonly Stack<Sort> sorts;

        public FromJsonVisitor(FromJson fromJson)
        {
            this.fromJson = fromJson;

            this.extents = new Stack<Data.IExtent>();
            this.predicates = new Stack<Data.IPredicate>();
            this.results = new Stack<Result>();
            this.selects = new Stack<Select>();
            this.nodes = new Stack<Node>();
            this.sorts = new Stack<Sort>();
        }

        public Pull Pull { get; private set; }

        public Data.IExtent Extent => this.extents?.Peek();

        public Select Select => this.selects?.Peek();

        public Procedure Procedure { get; private set; }

        public void VisitExtent(Allors.Protocol.Json.Data.Extent visited)
        {
            Data.IExtentOperator extentOperator = null;
            Data.IExtent sortable = null;

            switch (visited.k)
            {
                case ExtentKind.Filter:
                    if (string.IsNullOrWhiteSpace(visited.t))
                    {
                        throw new Exception("Unknown object type for " + visited.k);
                    }

                    var objectType = this.FindComposite(visited.t, "The extent", inWorkspace: true);
                    var extent = new Extent(objectType);
                    sortable = extent;

                    this.extents.Push(extent);

                    if (visited.p != null)
                    {
                        this.ReadPredicate(visited.p, predicate => extent.Predicate = predicate);
                    }

                    break;

                case ExtentKind.Union:
                    extentOperator = new Data.Union();
                    break;

                case ExtentKind.Except:
                    extentOperator = new Data.Except();
                    break;

                case ExtentKind.Intersect:
                    extentOperator = new Data.Intersect();
                    break;

                default:
                    throw new Exception("Unknown extent kind " + visited.k);
            }

            sortable ??= extentOperator;

            if (visited.s?.Length > 0)
            {
                var length = visited.s.Length;

                sortable.Sorting = new Data.Sort[length];
                for (var i = 0; i < length; i++)
                {
                    var sorting = visited.s[i];
                    sorting.Accept(this);
                    sortable.Sorting[i] = this.sorts.Pop();
                }
            }

            if (extentOperator != null)
            {
                this.extents.Push(extentOperator);

                if (visited.o?.Length > 0)
                {
                    var length = visited.o.Length;

                    extentOperator.Operands = new Data.IExtent[length];
                    for (var i = 0; i < length; i++)
                    {
                        var operand = visited.o[i];
                        operand.Accept(this);
                        extentOperator.Operands[i] = this.extents.Pop();
                    }
                }
            }
        }

        public void VisitSelect(Allors.Protocol.Json.Data.Select visited)
        {
            var @select = new Select
            {
                PropertyType = (IPropertyType)this.FindAssociationType(visited.a, "The select") ?? this.FindRoleType(visited.r, "The select"),
                OfType = this.FindComposite(visited.o, "The select")
            };

            this.selects.Push(@select);

            if (visited.n != null)
            {
                visited.n.Accept(this);
                @select.Next = this.selects.Pop();
            }

            if (visited.i?.Length > 0)
            {
                @select.Include = new Node[visited.i.Length];
                for (var i = 0; i < visited.i.Length; i++)
                {
                    visited.i[i].Accept(this);
                    @select.Include[i] = this.nodes.Pop();
                }
            }
        }

        public void VisitNode(Allors.Protocol.Json.Data.Node visited)
        {
            var propertyType = (IPropertyType)this.FindAssociationType(visited.a, "The node") ?? this.FindRoleType(visited.r, "The node");
            var node = new Node(propertyType);

            this.nodes.Push(node);

            if (visited.n?.Length > 0)
            {
                foreach (var childNode in visited.n)
                {
                    childNode.Accept(this);
                    node.Add(this.nodes.Pop());
                }
            }
        }

        public void VisitPredicate(Predicate visited)
        {
            switch (visited.k)
            {
                case PredicateKind.And:
                    var and = new Data.And
                    {
                        Dependencies = visited.d,
                    };

                    this.predicates.Push(and);

                    if (visited.ops?.Length > 0)
                    {
                        var length = visited.ops.Length;

                        and.Operands = new Data.IPredicate[length];
                        for (var i = 0; i < length; i++)
                        {
                            var index = i;
                            this.ReadPredicate(visited.ops[i], predicate => and.Operands[index] = predicate);
                        }
                    }

                    break;

                case PredicateKind.Or:
                    var or = new Data.Or
                    {
                        Dependencies = visited.d
                    };

                    this.predicates.Push(or);

                    if (visited.ops?.Length > 0)
                    {
                        var length = visited.ops.Length;

                        or.Operands = new Data.IPredicate[length];
                        for (var i = 0; i < length; i++)
                        {
                            var index = i;
                            this.ReadPredicate(visited.ops[i], predicate => or.Operands[index] = predicate);
                        }
                    }

                    break;

                case PredicateKind.Not:
                    var not = new Data.Not
                    {
                        Dependencies = visited.d,
                    };

                    this.predicates.Push(not);

                    if (visited.op != null)
                    {
                        this.ReadPredicate(visited.op, predicate => not.Operand = predicate);
                    }

                    break;

                default:
                    var where = $"The {visited.k} predicate";
                    var associationType = this.FindAssociationType(visited.a, where);
                    var roleType = this.FindRoleType(visited.r, where);
                    var propertyType = (IPropertyType)associationType ?? roleType;

                    switch (visited.k)
                    {
                        case PredicateKind.InstanceOf:

                            if (visited.p != null && this.readingPull?.Arguments?.HasArgument(visited.p) == true)
                            {
                                this.readingPull.Arguments.ResolveMetaObject(visited.p);
                            }

                            var instanceOf = new Data.Instanceof(propertyType)
                            {
                                Dependencies = visited.d,
                                ObjectType = this.FindComposite(visited.o, where, inWorkspace: true),
                                Parameter = visited.p,
                            };

                            this.predicates.Push(instanceOf);
                            break;

                        case PredicateKind.Exists:

                            // The role that a parameter names would be known only when the extent runs.
                            if (this.readingPull != null && visited.p != null)
                            {
                                throw InvalidRequestException.ParameterisedExists();
                            }

                            var exists = new Data.Exists(propertyType)
                            {
                                Dependencies = visited.d,
                                Parameter = visited.p,
                            };

                            this.predicates.Push(exists);
                            break;

                        case PredicateKind.Contains:

                            if (this.readingPull != null && propertyType?.IsOne == true)
                            {
                                var endpoint = propertyType is IRoleType ? "a role" : "an association";
                                throw new InvalidRequestException($"{where} needs {endpoint} with multiplicity many.");
                            }

                            var contains = new Data.Contains(propertyType)
                            {
                                Dependencies = visited.d,
                                Parameter = visited.p,
                            };

                            if (visited.ob.HasValue)
                            {
                                this.ResolveComparison(contains, visited.p, visited.ob.Value);
                            }

                            this.predicates.Push(contains);
                            break;

                        case PredicateKind.ContainedIn:

                            var containedIn = new Data.ContainedIn(propertyType)
                            {
                                Dependencies = visited.d,
                                Parameter = visited.p
                            };

                            this.predicates.Push(containedIn);

                            // A list or a parameter takes precedence over the nested extent, which is then not read.
                            if (visited.obs != null)
                            {
                                this.fromJson.Resolve(containedIn, visited.obs);
                            }
                            else if (visited.p == null && visited.e != null)
                            {
                                visited.e.Accept(this);
                                containedIn.Extent = this.extents.Pop();
                            }

                            break;

                        case PredicateKind.Equals:

                            if (this.readingPull != null && propertyType?.IsMany == true)
                            {
                                var endpoint = propertyType is IRoleType ? "a role" : "an association";
                                throw new InvalidRequestException($"{where} needs {endpoint} with multiplicity one.");
                            }

                            var equals = new Data.Equals(propertyType)
                            {
                                Dependencies = visited.d,
                                Parameter = visited.p,
                                Path = this.FindRoleType(visited.pa, where)
                            };

                            this.predicates.Push(equals);

                            if (visited.ob != null)
                            {
                                this.ResolveComparison(equals, visited.p, visited.ob.Value);
                            }
                            else if (visited.v != null)
                            {
                                if (roleType?.ObjectType.IsUnit == true)
                                {
                                    equals.Value = this.fromJson.UnitConvert.UnitFromJson(((IRoleType)propertyType).ObjectType.Tag, visited.v);
                                }
                                else
                                {
                                    var id = XmlConvert.ToInt64(visited.v.ToString());
                                    this.ResolveComparison(equals, visited.p, id);
                                }
                            }

                            break;

                        case PredicateKind.Between:

                            NeedsRole(roleType, where);
                            var between = new Data.Between(roleType)
                            {
                                Dependencies = visited.d,
                                Parameter = visited.p,
                                Values = visited.vs?.Select(v => this.fromJson.UnitConvert.UnitFromJson(roleType.ObjectType.Tag, v)).ToArray(),
                                Paths = visited.pas?.Select(v => this.FindRoleType(v, where)).ToArray()
                            };

                            this.predicates.Push(between);

                            break;

                        case PredicateKind.GreaterThan:

                            NeedsRole(roleType, where);
                            var greaterThan = new Data.GreaterThan(roleType)
                            {
                                Dependencies = visited.d,
                                Parameter = visited.p,
                                Value = this.fromJson.UnitConvert.UnitFromJson(roleType.ObjectType.Tag, visited.v),
                                Path = this.FindRoleType(visited.pa, where)
                            };

                            this.predicates.Push(greaterThan);

                            break;

                        case PredicateKind.LessThan:

                            NeedsRole(roleType, where);
                            var lessThan = new Data.LessThan(roleType)
                            {
                                Dependencies = visited.d,
                                Parameter = visited.p,
                                Value = this.fromJson.UnitConvert.UnitFromJson(roleType.ObjectType.Tag, visited.v),
                                Path = this.FindRoleType(visited.pa, where)
                            };

                            this.predicates.Push(lessThan);

                            break;

                        case PredicateKind.Like:

                            NeedsRole(roleType, where);
                            var like = new Data.Like(roleType)
                            {
                                Dependencies = visited.d,
                                Parameter = visited.p,
                                Value = this.fromJson.UnitConvert.UnitFromJson(roleType.ObjectType.Tag, visited.v)?.ToString(),
                            };

                            this.predicates.Push(like);

                            break;

                        default:
                            throw new Exception("Unknown predicate kind " + visited.k);
                    }

                    break;
            }
        }

        public void VisitPull(Allors.Protocol.Json.Data.Pull visited)
        {
            var pull = new Pull
            {
                ExtentRef = visited.er,
                ObjectType = !string.IsNullOrWhiteSpace(visited.t) ? this.FindComposite(visited.t, "The pull", inWorkspace: true) : null,
                Arguments = visited.a != null ? new Arguments(visited.a, this.fromJson) : null,
            };

            if (visited.o != null)
            {
                this.fromJson.Resolve(pull, visited.o.Value);
            }

            if (visited.e != null)
            {
                this.readingPull = pull;
                try
                {
                    visited.e.Accept(this);
                }
                finally
                {
                    this.readingPull = null;
                }

                pull.Extent = this.extents.Pop();
            }

            if (visited.r?.Length > 0)
            {
                var length = visited.r.Length;

                pull.Results = new Result[length];
                for (var i = 0; i < length; i++)
                {
                    var result = visited.r[i];
                    result.Accept(this);
                    pull.Results[i] = this.results.Pop();
                }
            }

            this.Pull = pull;
        }

        public void VisitResult(Allors.Protocol.Json.Data.Result visited)
        {
            var result = new Result
            {
                SelectRef = visited.r,
                Name = visited.n,
                Skip = visited.k,
                Take = visited.t,
            };

            if (visited.s != null)
            {
                visited.s.Accept(this);
                result.Select = this.selects.Pop();
            }

            if (visited.i?.Length > 0)
            {
                result.Include = new Node[visited.i.Length];
                for (var i = 0; i < visited.i.Length; i++)
                {
                    visited.i[i].Accept(this);
                    result.Include[i] = this.nodes.Pop();
                }
            }
            this.results.Push(result);
        }

        public void VisitSort(Allors.Protocol.Json.Data.Sort visited)
        {
            var sort = new Sort
            {
                SortDirection = visited.d ?? SortDirection.Ascending,
                RoleType = !string.IsNullOrWhiteSpace(visited.r) ? this.FindRoleType(visited.r, "The sort") : null,
            };

            this.sorts.Push(sort);
        }

        public void VisitProcedure(Allors.Protocol.Json.Data.Procedure procedure)
        {
            this.Procedure = new Procedure(procedure.n)
            {
                Values = procedure.v,
            };

            this.fromJson.Resolve(this.Procedure, procedure.c, procedure.o, procedure.p);
        }

        private static void NeedsRole(IRoleType roleType, string where)
        {
            if (roleType == null)
            {
                throw new InvalidRequestException($"{where} needs a role.");
            }
        }

        private void ReadPredicate(Predicate visited, Action<Data.IPredicate> assign)
        {
            this.replacePredicate = assign;
            visited.Accept(this);
            assign(this.predicates.Pop());
        }

        private void ResolveComparison(Data.IPropertyPredicate comparison, string parameter, long id)
        {
            // In a pull, the argument of a parameter names the object.
            if (this.readingPull != null && parameter != null)
            {
                return;
            }

            // A saved extent can outlive an object named in its comparison. If a parameter supplies the object,
            // keep the parameter even when the saved literal has gone.
            if (this.extents.TryPeek(out var extent) && extent is Extent filter)
            {
                var replace = parameter == null ? this.replacePredicate : null;
                this.fromJson.Resolve(new ComparisonResolver(comparison, id, replace, filter.ObjectType));
            }
            else if (comparison is Data.Equals equals)
            {
                this.fromJson.Resolve(equals, id);
            }
            else
            {
                this.fromJson.Resolve((Data.Contains)comparison, id);
            }
        }

        // A tag that names nothing in the model, or something of another kind, refuses the request.
        private IComposite FindComposite(string tag, string where, bool inWorkspace = false) =>
            this.fromJson.MetaPopulation.FindComposite(tag, where, inWorkspace ? this.fromJson.AllowedClasses : null);

        private IAssociationType FindAssociationType(string tag, string where) => this.FindRelationType(tag, where)?.AssociationType;

        private IRoleType FindRoleType(string tag, string where) => this.FindRelationType(tag, where)?.RoleType;

        private IRelationType FindRelationType(string tag, string where) =>
            tag == null ? null : this.Find(tag, where) as IRelationType ?? throw new InvalidRequestException($"{where} names the tag '{tag}', which is not the tag of a relation type.");

        private IMetaObject Find(string tag, string where) =>
            this.fromJson.MetaPopulation.FindByTag(tag) ?? throw new InvalidRequestException($"{where} names the tag '{tag}', which the model does not know.");
    }
}

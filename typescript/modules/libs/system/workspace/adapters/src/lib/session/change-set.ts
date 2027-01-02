import { IChangeSet, IObject } from '@allors/system/workspace/domain';
import {
  AssociationType,
  PropertyType,
  RelationType,
  RoleType,
} from '@allors/system/workspace/meta';

import { MapMap } from '../collections/map-map';
import { frozenEmptySet } from '../collections/frozen-empty-set';
import { IRange, Ranges } from '../collections/ranges/ranges';

import { Session } from './session';

export class ChangeSet implements IChangeSet {
  associationsByRoleType: Map<RoleType, Set<IObject>>;
  rolesByAssociationType: Map<AssociationType, Set<IObject>>;

  private ranges: Ranges<IObject>;

  public constructor(public session: Session, public created: Set<IObject>) {
    this.associationsByRoleType = new Map();
    this.rolesByAssociationType = new Map();
    this.created ??= frozenEmptySet as Set<IObject>;

    this.ranges = this.session.ranges;
  }

  public addSessionStateChanges(
    sessionStateChangeSet: MapMap<PropertyType, IObject, unknown>
  ) {
    for (const [propertyType, map] of sessionStateChangeSet.mapMap) {
      const strategies = new Set<IObject>();

      for (const [strategy] of map) {
        strategies.add(strategy);
      }

      if (propertyType.isAssociationType) {
        this.rolesByAssociationType.set(
          propertyType as AssociationType,
          strategies
        );
      } else if (propertyType.isRoleType) {
        this.associationsByRoleType.set(propertyType as RoleType, strategies);
      } else {
        throw new Error(`PropertyType ${propertyType.name} is not supported`);
      }
    }
  }

  //  Compares a role as a checkpoint holds it: a pending edit holds objects,
  //  a record holds ids.
  public diffRole(
    association: IObject,
    roleType: RoleType,
    current: unknown,
    previous: unknown
  ) {
    if (current === previous) {
      return;
    }

    const relationType = roleType.relationType;

    if (roleType.objectType.isUnit) {
      this.diffUnit(association, relationType, current, previous);
      return;
    }

    const members = (role: unknown): (IObject | number)[] =>
      Array.isArray(role) ? role : role != null ? [role as IObject] : [];
    const id = (member: IObject | number): number =>
      typeof member === 'number' ? member : member.id;

    const currentMembers = members(current);
    const previousMembers = members(previous);
    const currentIds = new Set(currentMembers.map(id));
    const previousIds = new Set(previousMembers.map(id));

    const changed = [
      ...previousMembers.filter((v) => !currentIds.has(id(v))),
      ...currentMembers.filter((v) => !previousIds.has(id(v))),
    ];

    for (const member of changed) {
      this.addRole(
        relationType,
        typeof member === 'number' ? this.session.getObject(member) : member
      );
    }

    if (changed.length > 0) {
      this.addAssociation(relationType, association);
    }
  }

  public diffUnit(
    association: IObject,
    relationType: RelationType,
    current: unknown,
    previous: unknown
  ) {
    //  A record leaves out a role without a value, where an edit holds null,
    //  and each record holds a Date of its own for the same instant.
    const equal =
      current instanceof Date && previous instanceof Date
        ? current.getTime() === previous.getTime()
        : (current ?? null) === (previous ?? null);

    if (!equal) {
      this.addAssociation(relationType, association);
    }
  }

  public diffCompositeStrategyRecord(
    association: IObject,
    relationType: RelationType,
    current: IObject,
    previous: number
  ) {
    if (current?.id === previous) {
      return;
    }

    if (previous != null) {
      const previousStrategy = (this.session as Session).getObject(previous);
      if (previousStrategy) {
        this.addRole(relationType, previousStrategy);
      }
    }

    if (current != null) {
      this.addRole(relationType, current);
    }

    this.addAssociation(relationType, association);
  }

  public diffCompositeRecordRecord(
    association: IObject,
    relationType: RelationType,
    current: number,
    previous: number
  ) {
    if (current === previous) {
      return;
    }

    if (previous != null) {
      this.addRole(relationType, (this.session as Session).getObject(previous));
    }

    if (current != null) {
      this.addRole(relationType, (this.session as Session).getObject(current));
    }

    this.addAssociation(relationType, association);
  }

  public diffCompositeStrategyStrategy(
    association: IObject,
    relationType: RelationType,
    current: IObject,
    previous: IObject
  ) {
    if (current === previous) {
      return;
    }

    if (previous != null) {
      this.addRole(relationType, previous);
    }

    if (current != null) {
      this.addRole(relationType, current);
    }

    this.addAssociation(relationType, association);
  }

  public diffCompositesStrategyRecord(
    association: IObject,
    relationType: RelationType,
    current: IRange<IObject>,
    previousRange: IRange<number>
  ) {
    const previous = this.toObjects(previousRange);
    this.diffCompositesStrategyStrategy(
      association,
      relationType,
      current,
      previous
    );
  }

  public diffCompositesRecordRecord(
    association: IObject,
    relationType: RelationType,
    currentRange: IRange<number>,
    previousRange: IRange<number>
  ) {
    const current = this.toObjects(currentRange);
    const previous = this.toObjects(previousRange);
    this.diffCompositesStrategyStrategy(
      association,
      relationType,
      current,
      previous
    );
  }

  public diffCompositesStrategyStrategy(
    association: IObject,
    relationType: RelationType,
    current: IRange<IObject>,
    previous: IRange<IObject>
  ) {
    let hasChange = false;

    for (const v of this.ranges.enumerate(previous)) {
      if (!this.ranges.has(current, v)) {
        this.addRole(relationType, v);
        hasChange = true;
      }
    }

    for (const v of this.ranges.enumerate(current)) {
      if (!this.ranges.has(previous, v)) {
        this.addRole(relationType, v);
        hasChange = true;
      }
    }

    if (hasChange) {
      this.addAssociation(relationType, association);
    }
  }

  //  A record orders a collection by id. The session compares objects by the key
  //  that each had when the session first held it, which a push leaves unchanged.
  private toObjects(range: IRange<number>): IRange<IObject> {
    return this.ranges.importFrom(
      range?.map((v) => (this.session as Session).getObject(v))
    );
  }

  private addAssociation(relationType: RelationType, association: IObject) {
    if (association == null) {
      // TODO: Investigate
      return;
    }

    const roleType = relationType.roleType;

    let associations = this.associationsByRoleType.get(roleType);
    if (!associations) {
      associations = new Set();
      this.associationsByRoleType.set(roleType, associations);
    }

    associations.add(association);
  }

  private addRole(relationType: RelationType, role: IObject) {
    if (role == null) {
      // TODO: Investigate
      return;
    }

    const associationType = relationType.associationType;

    let roles = this.rolesByAssociationType.get(associationType);
    if (!roles) {
      roles = new Set();
      this.rolesByAssociationType.set(associationType, roles);
    }

    roles.add(role);
  }
}

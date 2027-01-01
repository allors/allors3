import { WorkspaceInitialVersion } from '@allors/system/workspace/adapters';
import { C1, Person } from '@allors/default/workspace/domain';
import { IObject, Pull } from '@allors/system/workspace/domain';
import { Fixture, name_c1A, name_c1B, name_c1C } from '../fixture';
import '../matchers';

let fixture: Fixture;

beforeEach(async () => {
  fixture = new Fixture();
  await fixture.init();
});

test('pushNewObject', async () => {
  const { workspace, m } = fixture;
  const session = workspace.createSession();

  const newObject = session.create<C1>(m.C1);

  const pushResult = await session.push();

  expect(pushResult.hasErrors).toBeFalsy();

  for (const roleType of m.C1.roleTypes) {
    expect(newObject.strategy.canRead(roleType)).toBeTruthy();
    expect(newObject.strategy.existRole(roleType)).toBeFalsy();
  }

  for (const associationType of m.C1.associationTypes) {
    if (associationType.isOne) {
      const association =
        newObject.strategy.getCompositeAssociation<IObject>(associationType);
      expect(association).toBeNull();
    } else {
      const association =
        newObject.strategy.getCompositesAssociation<IObject>(associationType);
      expect(association.length).toBe(0);
    }
  }
});

test('pushAndPullNewObject', async () => {
  const { workspace, m } = fixture;
  const session = workspace.createSession();

  const newObject = session.create<C1>(m.C1);

  const pushResult = await session.push();

  expect(pushResult.hasErrors).toBeFalsy();

  await session.pull([{ object: newObject }]);

  for (const roleType of m.C1.roleTypes) {
    const x = newObject.strategy.canRead(roleType);
    if (!x) {
      console.debug();
    }

    expect(newObject.strategy.canRead(roleType)).toBeTruthy();
    expect(newObject.strategy.existRole(roleType)).toBeFalsy();
  }

  for (const associationType of m.C1.associationTypes) {
    if (associationType.isOne) {
      const association =
        newObject.strategy.getCompositeAssociation<IObject>(associationType);
      expect(association).toBeNull();
    } else {
      const association =
        newObject.strategy.getCompositesAssociation<IObject>(associationType);
      expect(association.length).toBe(0);
    }
  }
});

test('pushNewObjectWithChangedRoles', async () => {
  const { workspace, m } = fixture;
  const session = workspace.createSession();

  const newObject = session.create<C1>(m.C1);
  newObject.C1AllorsString = 'A new object';

  const pushResult = await session.push();

  expect(pushResult.hasErrors).toBeFalsy();

  await session.pull([{ object: newObject }]);

  expect(newObject.C1AllorsString).toBe('A new object');
});

test('pushExistingObjectWithChangedRoles', async () => {
  const { workspace, m } = fixture;
  const session = workspace.createSession();

  const c1a = await fixture.pullC1(session, name_c1A);

  c1a.C1AllorsString = 'X';

  const pushResult = await session.push();

  expect(pushResult.hasErrors).toBeFalsy();

  await session.pull([{ object: c1a }]);

  expect(c1a.C1AllorsString).toBe('X');
});

test('changesBeforeCheckpointShouldBePushed', async () => {
  const { workspace, m } = fixture;
  const session1 = workspace.createSession();
  const session2 = workspace.createSession();

  const c1a_1 = await fixture.pullC1(session1, name_c1A);

  c1a_1.C1AllorsString = 'X';

  const changeSet = session1.checkpoint();

  expect(changeSet.associationsByRoleType.size).toBe(1);

  const pushResult = await session1.push();

  expect(pushResult.hasErrors).toBeFalsy();

  const result = await session2.pull([{ object: c1a_1 }]);
  const c1a_2 = result.object<C1>(m.C1);

  expect(c1a_2.C1AllorsString).toBe('X');
});

test('pushShouldUpdateId', async () => {
  const { workspace, m } = fixture;
  const session = workspace.createSession();

  const person = session.create<Person>(m.Person);
  person.FirstName = 'Johny';
  person.LastName = 'Doey';

  expect(person.id).toBeLessThan(0);

  const pushResult = await session.push();

  expect(pushResult.hasErrors).toBeFalsy();

  expect(person.id).toBeGreaterThan(0);
});

test('pushShouldNotUpdateVersion', async () => {
  const { workspace, m } = fixture;
  const session = workspace.createSession();

  const person = session.create<Person>(m.Person);
  person.FirstName = 'Johny';
  person.LastName = 'Doey';

  expect(person.strategy.version).toBe(WorkspaceInitialVersion);

  const pushResult = await session.push();

  expect(pushResult.hasErrors).toBeFalsy();

  expect(person.strategy.version).toBe(WorkspaceInitialVersion);
});

test('pushShouldDerive', async () => {
  const { workspace, m } = fixture;
  const session = workspace.createSession();

  const person = session.create<Person>(m.Person);
  person.FirstName = 'Johny';
  person.LastName = 'Doey';

  const pushResult = await session.push();

  expect(pushResult.hasErrors).toBeFalsy();

  await session.pull([{ object: person }]);

  expect(person.DomainFullName).toBe('Johny Doey');
});

test('pushTwice', async () => {
  const { workspace, m } = fixture;
  const session = workspace.createSession();

  const c1x = session.create<C1>(m.C1);
  const c1y = session.create<C1>(m.C1);
  c1x.C1C1Many2One = c1y;

  let pushResult = await session.push();

  expect(pushResult.hasErrors).toBeFalsy();

  pushResult = await session.push();

  expect(pushResult.hasErrors).toBeFalsy();
});

test('pushCollectionAfterMemberReceivesDatabaseId', async () => {
  const { workspace, m } = fixture;
  const session = workspace.createSession();
  const pull: Pull = { extent: { kind: 'Filter', objectType: m.C1 } };
  const objects = (await session.pull(pull)).collection<C1>(m.C1);
  const source = objects.find((v) => v.Name === name_c1B);
  const existing = objects.find((v) => v.Name === name_c1C);
  const created = session.create<C1>(m.C1);

  // c1B holds itself.
  source.addC1C1Many2Many(created);
  expect((await session.push()).hasErrors).toBe(false);
  expect((await session.pull(pull)).hasErrors).toBe(false);

  source.addC1C1Many2Many(existing);
  expect((await session.push()).hasErrors).toBe(false);
  expect((await session.pull(pull)).hasErrors).toBe(false);
  expect(source.C1C1Many2Manies.map((v) => v.id).sort((a, b) => a - b)).toEqual(
    [source.id, existing.id, created.id].sort((a, b) => a - b)
  );

  source.C1C1Many2Manies = [...source.C1C1Many2Manies];
  expect(source.strategy.hasChanges).toBe(false);
});

test('pushAssignedCollectionAfterMemberReceivesDatabaseId', async () => {
  const { workspace, m } = fixture;
  const session = workspace.createSession();
  const pull: Pull = { extent: { kind: 'Filter', objectType: m.C1 } };
  const objects = (await session.pull(pull)).collection<C1>(m.C1);
  const source = objects.find((v) => v.Name === name_c1B);
  const existing = objects.find((v) => v.Name === name_c1C);
  const created = session.create<C1>(m.C1);

  // c1B holds itself.
  source.addC1C1Many2Many(created);
  expect((await session.push()).hasErrors).toBe(false);
  expect((await session.pull(pull)).hasErrors).toBe(false);

  source.C1C1Many2Manies = [source, created, existing];
  expect((await session.push()).hasErrors).toBe(false);
  expect((await session.pull(pull)).hasErrors).toBe(false);
  expect(source.C1C1Many2Manies.map((v) => v.id).sort((a, b) => a - b)).toEqual(
    [source.id, existing.id, created.id].sort((a, b) => a - b)
  );
});

test('collectionFindsMemberAfterItReceivesDatabaseId', async () => {
  const { workspace, m } = fixture;
  const session = workspace.createSession();
  const pull: Pull = { extent: { kind: 'Filter', objectType: m.C1 } };
  const objects = (await session.pull(pull)).collection<C1>(m.C1);
  const source = objects.find((v) => v.Name === name_c1B);
  const created = session.create<C1>(m.C1);

  // c1B holds itself.
  source.addC1C1Many2Many(created);
  expect((await session.push()).hasErrors).toBe(false);
  expect((await session.pull(pull)).hasErrors).toBe(false);
  expect(created.C1sWhereC1C1Many2Many).toContain(source);

  source.addC1C1Many2Many(created);
  expect(source.C1C1Many2Manies.length).toBe(2);
  expect(source.strategy.hasChanges).toBe(false);

  source.removeC1C1Many2Many(created);
  expect(source.C1C1Many2Manies.length).toBe(1);
  expect((await session.push()).hasErrors).toBe(false);
  expect((await session.pull(pull)).hasErrors).toBe(false);
  expect(source.C1C1Many2Manies.map((v) => v.id)).toEqual([source.id]);

  const verification = fixture.createWorkspace().createSession();
  const verified = (await verification.pull(pull)).collection<C1>(m.C1);
  expect(
    verified.find((v) => v.id === source.id).C1C1Many2Manies.map((v) => v.id)
  ).toEqual([source.id]);
});

test.each([false, true])(
  'pushOneToManyMoveAfterMemberReceivesDatabaseId, assigning the collection: %s',
  async (assignCollection) => {
    const { workspace, m } = fixture;
    const session = workspace.createSession();
    const pull: Pull = { extent: { kind: 'Filter', objectType: m.C1 } };
    const objects = (await session.pull(pull)).collection<C1>(m.C1);
    const source = objects.find((v) => v.Name === name_c1B);
    const destination = objects.find((v) => v.Name === name_c1A);
    const created = session.create<C1>(m.C1);

    // c1B holds itself, and c1A holds nothing.
    source.addC1C1One2Many(created);
    expect((await session.push()).hasErrors).toBe(false);
    expect((await session.pull(pull)).hasErrors).toBe(false);

    if (assignCollection) {
      destination.C1C1One2Manies = [created];
    } else {
      destination.addC1C1One2Many(created);
    }

    expect(source.C1C1One2Manies.length).toBe(1);
    expect(source.C1C1One2Manies[0]).toBe(source);
    expect(created.C1WhereC1C1One2Many).toBe(destination);
    expect((await session.push()).hasErrors).toBe(false);

    const verification = fixture.createWorkspace().createSession();
    const verified = (await verification.pull(pull)).collection<C1>(m.C1);
    expect(
      verified.find((v) => v.id === source.id).C1C1One2Manies.map((v) => v.id)
    ).toEqual([source.id]);
    expect(
      verified
        .find((v) => v.id === destination.id)
        .C1C1One2Manies.map((v) => v.id)
    ).toEqual([created.id]);
  }
);

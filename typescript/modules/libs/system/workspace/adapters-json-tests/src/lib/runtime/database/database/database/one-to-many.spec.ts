import {
  SingleSessionContext,
  MultipleSessionContext,
  databaseModes,
} from '../../../context';
import { C1 } from '@allors/default/workspace/domain';
import { Pull } from '@allors/system/workspace/domain';
import {
  Fixture,
  name_c1A,
  name_c1B,
  name_c1C,
  name_c1D,
} from '../../../../fixture';
import '../../../../matchers';

const pushes = [
  // eslint-disable-next-line @typescript-eslint/no-empty-function
  async () => {},
  async (session) => await session.push(),
];

function* contextFactories() {
  yield () => singleSessionContext;
  // yield () => new SingleSessionContext(fixture, 'Single');
  yield () => multipleSessionContext;
  // yield () => new MultipleSessionContext(fixture, 'Multiple');
}

let fixture: Fixture;
let singleSessionContext: SingleSessionContext;
let multipleSessionContext: MultipleSessionContext;

beforeEach(async () => {
  fixture = new Fixture();
  await fixture.init();
  singleSessionContext = new SingleSessionContext(fixture, 'Single shared');
  multipleSessionContext = new MultipleSessionContext(
    fixture,
    'Multiple shared'
  );
});

test('databaseOneToManySetRole', async () => {
  for (const push of pushes) {
    for (const mode1 of databaseModes) {
      for (const mode2 of databaseModes) {
        for (const contextFactory of contextFactories()) {
          const ctx = contextFactory();
          const { session1, session2 } = ctx;
          const { m } = fixture;

          const c1x_1 = await ctx.create<C1>(session1, m.C1, mode1);
          const c1y_2 = await ctx.create<C1>(session2, m.C1, mode2);

          expect(c1x_1).toBeDefined();
          expect(c1y_2).toBeDefined();

          await session2.push();
          const result = await session1.pull({ object: c1y_2 });

          const c1y_1 = result.objects.values().next().value as C1;

          expect(c1y_1).toBeDefined();

          if (!c1x_1.canWriteC1C1Many2Manies) {
            await session1.pull({ object: c1x_1 });
          }

          c1x_1.addC1C1One2Many(c1y_1);

          expect(c1x_1.C1C1One2Manies.length).toBe(1);
          expect(c1x_1.C1C1One2Manies).toContain(c1y_1);
          expect(c1y_1.C1WhereC1C1One2Many).toBe(c1x_1);

          await push(session1);

          expect(c1x_1.C1C1One2Manies.length).toBe(1);
          expect(c1x_1.C1C1One2Manies).toContain(c1y_1);
          expect(c1y_1.C1WhereC1C1One2Many).toBe(c1x_1);
        }
      }
    }
  }
});

test('databaseOneToManySetRoleToNull', async () => {
  for (const push of pushes) {
    for (const mode1 of databaseModes) {
      for (const mode2 of databaseModes) {
        for (const contextFactory of contextFactories()) {
          const ctx = contextFactory();
          const { session1, session2 } = ctx;
          const { m } = fixture;

          const c1x_1 = await ctx.create<C1>(session1, m.C1, mode1);
          const c1y_2 = await ctx.create<C1>(session2, m.C1, mode2);

          expect(c1x_1).toBeDefined();
          expect(c1y_2).toBeDefined();

          await session2.push();
          const result = await session1.pull({ object: c1y_2 });

          const c1y_1 = result.objects.values().next().value as C1;

          expect(c1y_1).toBeDefined();

          if (!c1x_1.canWriteC1C1Many2Manies) {
            await session1.pull({ object: c1x_1 });
          }

          c1x_1.addC1C1One2Many(null);

          expect(c1x_1.C1C1One2Manies.length).toBe(0);
          expect(c1y_1.C1WhereC1C1One2Many).toBe(null);

          await push(session1);

          if (!c1x_1.canWriteC1C1Many2Manies) {
            await session1.pull({ object: c1x_1 });
          }

          c1x_1.addC1C1One2Many(c1y_1);

          expect(c1x_1.C1C1One2Manies.length).toBe(1);
          expect(c1x_1.C1C1One2Manies).toContain(c1y_1);
          expect(c1y_1.C1WhereC1C1One2Many).toBe(c1x_1);

          await push(session1);

          expect(c1x_1.C1C1One2Manies.length).toBe(1);
          expect(c1x_1.C1C1One2Manies).toContain(c1y_1);
          expect(c1y_1.C1WhereC1C1One2Many).toBe(c1x_1);
        }
      }
    }
  }
});

test('databaseOneToManyRemoveRole', async () => {
  for (const push of pushes) {
    for (const mode1 of databaseModes) {
      for (const mode2 of databaseModes) {
        for (const contextFactory of contextFactories()) {
          const ctx = contextFactory();
          const { session1, session2 } = ctx;
          const { m } = fixture;

          const c1x_1 = await ctx.create<C1>(session1, m.C1, mode1);
          const c1y_2 = await ctx.create<C1>(session2, m.C1, mode2);

          expect(c1x_1).toBeDefined();
          expect(c1y_2).toBeDefined();

          await session2.push();
          const result = await session1.pull({ object: c1y_2 });

          const c1y_1 = result.objects.values().next().value as C1;

          expect(c1y_1).toBeDefined();

          if (!c1x_1.canWriteC1C1Many2Manies) {
            await session1.pull({ object: c1x_1 });
          }

          c1x_1.addC1C1One2Many(c1y_1);

          await push(session1);

          if (!c1x_1.canWriteC1C1Many2Manies) {
            await session1.pull({ object: c1x_1 });
          }

          c1x_1.removeC1C1One2Many(c1y_1);

          expect(c1x_1.C1C1One2Manies.length).toBe(0);
          expect(c1y_1.C1WhereC1C1One2Many).toBe(null);

          await push(session1);

          expect(c1x_1.C1C1One2Manies.length).toBe(0);
          expect(c1y_1.C1WhereC1C1One2Many).toBe(null);
        }
      }
    }
  }
});

test('databaseOneToManyRemoveNullRole', async () => {
  for (const push of pushes) {
    for (const mode1 of databaseModes) {
      for (const mode2 of databaseModes) {
        for (const contextFactory of contextFactories()) {
          const ctx = contextFactory();
          const { session1, session2 } = ctx;
          const { m } = fixture;

          const c1x_1 = await ctx.create<C1>(session1, m.C1, mode1);
          const c1y_2 = await ctx.create<C1>(session2, m.C1, mode2);

          expect(c1x_1).toBeDefined();
          expect(c1y_2).toBeDefined();

          await session2.push();
          const result = await session1.pull({ object: c1y_2 });

          const c1y_1 = result.objects.values().next().value as C1;

          expect(c1y_1).toBeDefined();

          if (!c1x_1.canWriteC1C1Many2Manies) {
            await session1.pull({ object: c1x_1 });
          }

          c1x_1.addC1C1One2Many(c1y_1);

          await push(session1);

          if (!c1x_1.canWriteC1C1Many2Manies) {
            await session1.pull({ object: c1x_1 });
          }

          c1x_1.removeC1C1One2Many(null);

          expect(c1x_1.C1C1One2Manies.length).toBe(1);
          expect(c1x_1.C1C1One2Manies).toContain(c1y_1);
          expect(c1y_1.C1WhereC1C1One2Many).toBe(c1x_1);

          await push(session1);

          expect(c1x_1.C1C1One2Manies.length).toBe(1);
          expect(c1x_1.C1C1One2Manies).toContain(c1y_1);
          expect(c1y_1.C1WhereC1C1One2Many).toBe(c1x_1);

          if (!c1x_1.canWriteC1C1Many2Manies) {
            await session1.pull({ object: c1x_1 });
          }

          c1x_1.removeC1C1One2Many(c1y_1);

          expect(c1x_1.C1C1One2Manies.length).toBe(0);
          expect(c1y_1.C1WhereC1C1One2Many).toBe(null);

          await push(session1);

          expect(c1x_1.C1C1One2Manies.length).toBe(0);
          expect(c1y_1.C1WhereC1C1One2Many).toBe(null);
        }
      }
    }
  }
});

test('databaseOneToManyAddingAMemberWithAnUnpulledSiblingLeavesBothCollectionsIntact', async () => {
  const { workspace } = fixture;
  const session = workspace.createSession();
  const destination = await fixture.pullC1(session, name_c1A);
  const member = await fixture.pullC1(session, name_c1C);

  // c1C holds itself and c1D, which the session has not pulled.
  expect(() => destination.addC1C1One2Many(member)).toThrow(
    'Object is not present in session.'
  );
  expect(session.hasChanges).toBe(false);
});

test('databaseOneToManyAssigningMembersWithAnUnpulledSiblingLeavesBothCollectionsIntact', async () => {
  const { workspace } = fixture;
  const session = workspace.createSession();
  const destination = await fixture.pullC1(session, name_c1A);
  const first = await fixture.pullC1(session, name_c1B);
  const second = await fixture.pullC1(session, name_c1C);

  // c1B holds itself; c1C holds itself and c1D, which the session has not pulled.
  expect(() => {
    destination.C1C1One2Manies = [first, second];
  }).toThrow('Object is not present in session.');
  expect(session.hasChanges).toBe(false);
});

test.each([false, true])(
  'databaseOneToManyMovingAMemberLeavesTheOtherMembersOfItsCollection, assigning the collection: %s',
  async (assignCollection) => {
    const { workspace, m } = fixture;
    const session = workspace.createSession();
    const pull: Pull = { extent: { kind: 'Filter', objectType: m.C1 } };
    const objects = (await session.pull(pull)).collection<C1>(m.C1);
    const destination = objects.find((v) => v.Name === name_c1A);
    const source = objects.find((v) => v.Name === name_c1C);
    const moved = objects.find((v) => v.Name === name_c1D);

    // c1C holds itself and c1D, and c1A holds nothing.
    if (assignCollection) {
      destination.C1C1One2Manies = [moved];
    } else {
      destination.addC1C1One2Many(moved);
    }

    expect(source.C1C1One2Manies.length).toBe(1);
    expect(source.C1C1One2Manies[0]).toBe(source);
    expect(destination.C1C1One2Manies.length).toBe(1);
    expect(destination.C1C1One2Manies[0]).toBe(moved);
    expect(moved.C1WhereC1C1One2Many).toBe(destination);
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
    ).toEqual([moved.id]);
  }
);

test('databaseOneToManyAssigningAMemberOfAnotherObjectKeepsTheMembersOfBothCollections', async () => {
  const { workspace, m } = fixture;
  const session = workspace.createSession();
  const pull: Pull = { extent: { kind: 'Filter', objectType: m.C1 } };
  const objects = (await session.pull(pull)).collection<C1>(m.C1);
  const destination = objects.find((v) => v.Name === name_c1B);
  const source = objects.find((v) => v.Name === name_c1C);
  const moved = objects.find((v) => v.Name === name_c1D);

  // c1B holds itself, and c1C holds itself and c1D.
  destination.C1C1One2Manies = [destination, moved];

  expect(source.C1C1One2Manies.length).toBe(1);
  expect(source.C1C1One2Manies[0]).toBe(source);
  expect(destination.C1C1One2Manies.length).toBe(2);
  expect(moved.C1WhereC1C1One2Many).toBe(destination);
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
      .sort((a, b) => a - b)
  ).toEqual([destination.id, moved.id].sort((a, b) => a - b));
});

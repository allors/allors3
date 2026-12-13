import { MatDialogRef } from '@angular/material/dialog';
import {
  FilterField,
  WorkspaceService,
} from '@allors/base/workspace/angular/foundation';
import { AllorsMaterialFilterFieldDialogComponent } from '@allors/base/workspace/angular-material/application';
import { M } from '@allors/default/workspace/meta';
import { PredicateKind } from '@allors/system/common/protocol-json';
import { predicateToJson } from '@allors/system/workspace/adapters-json';
import { config } from '../app.config';
import { AppFilterService } from './filter.service';

describe('Goods list filters', () => {
  const workspace = new WorkspaceService();
  config(workspace, null, '', '');
  const m = workspace.metaPopulation as M;

  it.each([
    [m.Good, m.Good.SalesDiscontinuationDate, 'discontinued'],
    [m.UnifiedGood, m.UnifiedGood.SalesDiscontinuationDate, 'discontinued'],
    [m.UnifiedGood, m.UnifiedGood.Photos, 'photos'],
  ] as const)(
    'uses a fixed role for an optional presence filter',
    (type, role, key) => {
      const filter = new AppFilterService(workspace, null).filter(type);
      const predicate = predicateToJson(filter.definition.predicate);
      const exists = predicate.ops.find(
        (v) => v.k === PredicateKind.Exists && v.r === role.relationType.tag
      );
      expect(exists).toBeDefined();
      expect(exists.p).toBeUndefined();
      expect(exists.d).toEqual([key]);
      expect(filter.parameters(filter.fields)).toEqual({});

      const byName = filter.definition.fieldDefinitions.find(
        (v) => v.parameter === 'name'
      );
      filter.addField(new FilterField({ definition: byName, value: 'A' }));
      expect(filter.parameters(filter.fields)).toEqual({ name: 'A%' });

      const definition = filter.definition.fieldDefinitions.find(
        (v) => v.name.toLowerCase() === key
      );
      expect(definition).toBeDefined();
      const ref = {
        close: jest.fn(),
      } as unknown as MatDialogRef<AllorsMaterialFilterFieldDialogComponent>;
      const dialog = new AllorsMaterialFilterFieldDialogComponent(ref, null, {
        filterBuilder: filter,
      });
      dialog.selected(definition);
      expect(ref.close).toHaveBeenCalled();
      expect(filter.parameters(filter.fields)).toEqual({
        name: 'A%',
        [key]: true,
      });
      filter.clearFields();
      expect(filter.parameters(filter.fields)).toEqual({});
    }
  );
});

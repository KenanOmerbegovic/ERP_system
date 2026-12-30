import { describe, expect, it } from 'vitest';

import { ArticleKind, ArticleTracking } from '@/api/generated/model';

import {
  emptyArticle,
  selectableGroups,
  toCreateRequest,
  toForm,
  toUpdateRequest,
  vatCodes,
} from './article-form';

const tools = { id: 'g1', code: 'ALAT', name: 'Alati', isActive: true };
const retired = { id: 'g2', code: 'STARO', name: 'Staro', isActive: false };

describe('article form', () => {
  it('FR_MD_05 offers active groups, and an inactive one only to an article already in it', () => {
    expect(selectableGroups([tools, retired], null)).toEqual([tools]);
    expect(selectableGroups([tools, retired], 'g1')).toEqual([tools]);
    expect(selectableGroups([tools, retired], 'g2')).toEqual([tools, retired]);
  });

  it('FR_MD_05 an article is not sent without a group', () => {
    const form = { ...emptyArticle(), code: 'A1', name: 'Vijak', unitOfMeasureId: 'u1' };

    expect(toCreateRequest(form)).toBeNull();
    expect(toUpdateRequest(form)).toBeNull();
    expect(toCreateRequest({ ...form, articleGroupId: 'g1' })?.articleGroupId).toBe('g1');
  });

  it('a service is never tracked', () => {
    const form = {
      ...emptyArticle(),
      type: ArticleKind.Service,
      tracking: ArticleTracking.Lot,
      unitOfMeasureId: 'u1',
      articleGroupId: 'g1',
    };

    expect(toCreateRequest(form)?.tracking).toBe(ArticleTracking.None);
  });

  it('saving an unchanged article sends its own values, without the tracking type', () => {
    const values = {
      code: 'A1',
      name: 'Brašno',
      type: ArticleKind.Goods,
      unitOfMeasureId: 'u1',
      articleGroupId: 'g2',
      defaultVatCode: 'PDV17',
      isActive: false,
    };

    expect(toUpdateRequest(toForm({ id: 'a1', tracking: ArticleTracking.Lot, ...values }))).toEqual(
      values,
    );
  });

  it('lists each VAT code once', () => {
    const rate = { id: 'r', name: 'Stopa', rate: 0.17, validFrom: '2025-01-01' };

    expect(
      vatCodes([
        { ...rate, code: 'PDV17' },
        { ...rate, code: 'PDV0' },
        { ...rate, code: 'PDV17', validFrom: '2025-07-01' },
      ]),
    ).toEqual(['PDV0', 'PDV17']);
  });
});

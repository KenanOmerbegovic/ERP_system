import {
  type ArticleGroupResponse,
  ArticleKind,
  type ArticleResponse,
  ArticleTracking,
  type CreateArticleRequest,
  type UpdateArticleRequest,
  type VatRateResponse,
} from '@/api/generated/model';

export interface ArticleForm {
  code: string;
  name: string;
  type: ArticleKind;
  /** Fixed once the article exists. */
  tracking: ArticleTracking;
  unitOfMeasureId: string | null;
  articleGroupId: string | null;
  defaultVatCode: string | null;
  isActive: boolean;
}

export function emptyArticle(): ArticleForm {
  return {
    code: '',
    name: '',
    type: ArticleKind.Goods,
    tracking: ArticleTracking.None,
    unitOfMeasureId: null,
    articleGroupId: null,
    defaultVatCode: null,
    isActive: true,
  };
}

export function toForm(article: ArticleResponse): ArticleForm {
  return {
    code: article.code,
    name: article.name,
    type: article.type,
    tracking: article.tracking,
    unitOfMeasureId: article.unitOfMeasureId,
    articleGroupId: article.articleGroupId,
    defaultVatCode: article.defaultVatCode,
    isActive: article.isActive,
  };
}

/** The groups an article may be put in: active ones, and the one it is already in even if that was deactivated. */
export function selectableGroups(
  groups: readonly ArticleGroupResponse[],
  currentGroupId: string | null,
): ArticleGroupResponse[] {
  return groups.filter((group) => group.isActive || group.id === currentGroupId);
}

/** Each VAT code once; a code has one rate per starting date. */
export function vatCodes(rates: readonly VatRateResponse[]): string[] {
  return [...new Set(rates.map((rate) => rate.code))].sort();
}

/** The update request, or null while the unit or the group is missing. */
export function toUpdateRequest(form: ArticleForm): UpdateArticleRequest | null {
  const { unitOfMeasureId, articleGroupId } = form;
  if (!unitOfMeasureId || !articleGroupId) {
    return null;
  }

  return {
    code: form.code,
    name: form.name,
    type: form.type,
    unitOfMeasureId,
    articleGroupId,
    defaultVatCode: form.defaultVatCode,
    isActive: form.isActive,
  };
}

/** The create request, or null while the unit or the group is missing. A service has no stock to track. */
export function toCreateRequest(form: ArticleForm): CreateArticleRequest | null {
  const request = toUpdateRequest(form);
  return (
    request && {
      ...request,
      tracking: form.type === ArticleKind.Service ? ArticleTracking.None : form.tracking,
    }
  );
}

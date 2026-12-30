<template>
  <q-page padding>
    <q-table
      v-model:pagination="pagination"
      :title="t('articles.title')"
      :rows="rows"
      :columns="columns"
      row-key="id"
      :loading="loading"
      :filter="search"
      :grid="$q.screen.lt.sm"
      :rows-per-page-options="[10, 25, 50, 100]"
      :rows-per-page-label="t('articles.rowsPerPage')"
      :pagination-label="paginationLabel"
      :no-data-label="t('articles.empty')"
      :loading-label="t('common.loading')"
      flat
      bordered
      @request="load"
      @row-click="(_event, row) => openEditor(row)"
    >
      <template #top-right>
        <div class="row q-gutter-sm items-start">
          <q-input
            v-model="search"
            :label="t('common.search')"
            :hint="t('articles.searchHint')"
            debounce="300"
            dense
            outlined
            clearable
          >
            <template #append><q-icon name="search" /></template>
          </q-input>
          <q-btn
            v-if="canWrite"
            color="primary"
            icon="add"
            :label="t('articles.add')"
            @click="openEditor(null)"
          />
        </div>
      </template>
      <template #body-cell-actions="props">
        <q-td :props="props" auto-width>
          <q-btn
            v-if="canWrite"
            flat
            round
            dense
            icon="edit"
            :aria-label="t('common.edit')"
            @click.stop="openEditor(props.row)"
          />
        </q-td>
      </template>
    </q-table>

    <q-banner v-if="failed" rounded class="bg-red-1 text-negative q-mt-md" role="alert">
      {{ t('articles.loadFailed') }}
      <template #action>
        <q-btn flat color="negative" :label="t('common.retry')" @click="reloadAll" />
      </template>
    </q-banner>

    <q-dialog v-model="editorOpen">
      <q-card style="width: 520px; max-width: 95vw">
        <q-form @submit="save">
          <q-card-section class="text-h6">
            {{ editing ? t('articles.edit') : t('articles.add') }}
          </q-card-section>
          <q-card-section class="q-gutter-md">
            <q-input
              v-model="form.code"
              :label="t('articles.code')"
              :rules="[required]"
              maxlength="50"
              outlined
              autofocus
            />
            <q-input
              v-model="form.name"
              :label="t('articles.name')"
              :rules="[required]"
              maxlength="200"
              outlined
            />
            <q-select
              v-model="form.articleGroupId"
              :options="groupOptions"
              :label="t('articles.group')"
              :hint="groupOptions.length === 0 ? t('articles.noGroups') : undefined"
              :rules="[required]"
              emit-value
              map-options
              outlined
            />
            <q-select
              v-model="form.type"
              :options="typeOptions"
              :label="t('articles.type')"
              :disable="editing !== null && editing.tracking !== ArticleTracking.None"
              emit-value
              map-options
              outlined
            />
            <q-select
              v-if="form.type === ArticleKind.Goods"
              v-model="form.tracking"
              :options="trackingOptions"
              :label="t('articles.tracking')"
              :hint="t('articles.trackingHint')"
              :disable="editing !== null"
              emit-value
              map-options
              outlined
            />
            <q-select
              v-model="form.unitOfMeasureId"
              :options="unitOptions"
              :label="t('articles.unit')"
              :rules="[required]"
              :disable="!canReadUnits"
              emit-value
              map-options
              outlined
            />
            <q-select
              v-model="form.defaultVatCode"
              :options="vatOptions"
              :label="t('articles.vatCode')"
              :disable="!canReadVatRates"
              clearable
              outlined
            />
            <q-toggle v-model="form.isActive" :label="t('articles.active')" />
            <div v-if="saveError" class="text-negative" role="alert">{{ saveError }}</div>
          </q-card-section>
          <q-card-actions align="right">
            <q-btn v-close-popup flat :label="t('common.cancel')" />
            <q-btn type="submit" color="primary" :label="t('common.save')" :loading="saving" />
          </q-card-actions>
        </q-form>
      </q-card>
    </q-dialog>
  </q-page>
</template>

<script setup lang="ts">
import type { QTableColumn, QTableProps } from 'quasar';
import { computed, onMounted, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  createArticle,
  listArticleGroups,
  listArticles,
  listUnitsOfMeasure,
  listVatRates,
  updateArticle,
} from '@/api/generated/erp-api';
import {
  type ArticleGroupResponse,
  ArticleKind,
  type ArticleResponse,
  ArticleTracking,
  type UnitOfMeasureResponse,
} from '@/api/generated/model';
import { CorePermissions } from '@/router/permissions';
import { useAuthStore } from '@/stores/auth';

import { problemCode } from '../warehouse/stock-document-form';
import {
  type ArticleForm,
  emptyArticle,
  selectableGroups,
  toCreateRequest,
  toForm,
  toUpdateRequest,
  vatCodes,
} from './article-form';

type RequestProps = Parameters<NonNullable<QTableProps['onRequest']>>[0];

const { t } = useI18n();
const auth = useAuthStore();

const rows = ref<ArticleResponse[]>([]);
const loading = ref(false);
const failed = ref(false);
const search = ref<string | null>('');
const pagination = ref({ sortBy: '', descending: false, page: 1, rowsPerPage: 25, rowsNumber: 0 });

const groups = ref<ArticleGroupResponse[]>([]);
const units = ref<UnitOfMeasureResponse[]>([]);
const vatOptions = ref<string[]>([]);

const canWrite = computed(() => auth.can(CorePermissions.articlesWrite));
const canReadUnits = computed(() => auth.can(CorePermissions.unitsOfMeasureRead));
const canReadVatRates = computed(() => auth.can(CorePermissions.vatRatesRead));
const required = (value: string | null) => !!value?.trim() || t('validation.required');

const typeOptions = computed(() =>
  Object.values(ArticleKind).map((value) => ({ value, label: t(`articles.types.${value}`) })),
);
const trackingOptions = computed(() =>
  Object.values(ArticleTracking).map((value) => ({
    value,
    label: t(`articles.trackings.${value}`),
  })),
);
const unitOptions = computed(() =>
  units.value.map((unit) => ({ value: unit.id, label: `${unit.code} – ${unit.name}` })),
);

// Search and paging happen on the server, so no column is sortable here.
const columns = computed<QTableColumn<ArticleResponse>[]>(() => [
  { name: 'code', label: t('articles.code'), field: 'code', align: 'left' },
  { name: 'name', label: t('articles.name'), field: 'name', align: 'left' },
  {
    name: 'group',
    label: t('articles.group'),
    field: (row) => groups.value.find((group) => group.id === row.articleGroupId)?.name ?? '',
    align: 'left',
  },
  {
    name: 'type',
    label: t('articles.type'),
    field: (row) => t(`articles.types.${row.type}`),
    align: 'left',
  },
  {
    name: 'unit',
    label: t('articles.unit'),
    field: (row) => units.value.find((unit) => unit.id === row.unitOfMeasureId)?.code ?? '',
    align: 'left',
  },
  {
    name: 'status',
    label: t('articles.status'),
    field: (row) => (row.isActive ? t('articles.active') : t('articles.inactive')),
    align: 'left',
  },
  { name: 'actions', label: '', field: () => '', align: 'right' },
]);

const paginationLabel = (first: number, last: number, total: number) =>
  t('articles.pagination', { first, last, total });

async function load(request: Pick<RequestProps, 'pagination'>) {
  const companyId = auth.companyId;
  if (!companyId) {
    return;
  }

  const { page = 1, rowsPerPage = pagination.value.rowsPerPage } = request.pagination;
  loading.value = true;
  failed.value = false;
  try {
    const result = await listArticles(companyId, {
      page,
      pageSize: rowsPerPage,
      ...(search.value ? { search: search.value } : {}),
    });
    rows.value = result.items;
    // The OpenAPI document types integers as number | string (.NET allows numeric strings).
    pagination.value = {
      ...pagination.value,
      page: Number(result.page),
      rowsPerPage: Number(result.pageSize),
      rowsNumber: Number(result.totalCount),
    };
  } catch {
    failed.value = true;
  } finally {
    loading.value = false;
  }
}

/** What the columns and the form choose from. Units and VAT rates have their own read permissions. */
async function loadChoices() {
  const companyId = auth.companyId;
  if (!companyId) {
    return;
  }

  try {
    const [groupList, unitList, rateList] = await Promise.all([
      listArticleGroups(companyId),
      canReadUnits.value ? listUnitsOfMeasure(companyId) : [],
      canReadVatRates.value ? listVatRates(companyId) : [],
    ]);
    groups.value = groupList;
    units.value = unitList;
    vatOptions.value = vatCodes(rateList);
  } catch {
    failed.value = true;
  }
}

async function reloadAll() {
  await load({ pagination: { ...pagination.value } });
  await loadChoices();
}

const editorOpen = ref(false);
const editing = ref<ArticleResponse | null>(null);
const form = ref<ArticleForm>(emptyArticle());
const saving = ref(false);
const saveError = ref<string | null>(null);

const groupOptions = computed(() =>
  selectableGroups(groups.value, editing.value?.articleGroupId ?? null).map((group) => ({
    value: group.id,
    label: `${group.code} – ${group.name}`,
  })),
);

function openEditor(article: ArticleResponse | null) {
  if (!canWrite.value) {
    return;
  }

  editing.value = article;
  form.value = article ? toForm(article) : emptyArticle();
  saveError.value = null;
  editorOpen.value = true;
}

function errorText(error: unknown): string {
  switch (problemCode(error)) {
    case 'Article.DuplicateCode':
      return t('articles.duplicateCode');
    case 'Article.GroupInactive':
      return t('articles.groupInactive');
    default:
      return t('articles.saveFailed');
  }
}

async function save() {
  const companyId = auth.companyId;
  if (!companyId) {
    return;
  }

  saving.value = true;
  saveError.value = null;
  try {
    if (editing.value) {
      const request = toUpdateRequest(form.value);
      if (!request) {
        return;
      }

      await updateArticle(companyId, editing.value.id, request);
    } else {
      const request = toCreateRequest(form.value);
      if (!request) {
        return;
      }

      await createArticle(companyId, request);
    }

    editorOpen.value = false;
    await load({ pagination: { ...pagination.value } });
  } catch (error) {
    saveError.value = errorText(error);
  } finally {
    saving.value = false;
  }
}

onMounted(reloadAll);

// Another company's articles: start again on page one.
watch(
  () => auth.companyId,
  () => {
    pagination.value.page = 1;
    void reloadAll();
  },
);
</script>

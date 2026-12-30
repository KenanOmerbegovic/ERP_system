<template>
  <q-page padding>
    <q-table
      :title="t('articleGroups.title')"
      :rows="rows"
      :columns="columns"
      row-key="id"
      :loading="loading"
      :grid="$q.screen.lt.sm"
      :rows-per-page-options="[0]"
      :no-data-label="t('articleGroups.empty')"
      :loading-label="t('common.loading')"
      flat
      bordered
      hide-pagination
      @row-click="(_event, row) => openEditor(row)"
    >
      <template #top-right>
        <q-btn
          v-if="canManage"
          color="primary"
          icon="add"
          :label="t('articleGroups.add')"
          @click="openEditor(null)"
        />
      </template>
      <template #body-cell-actions="props">
        <q-td :props="props" auto-width>
          <q-btn
            v-if="canManage"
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
    <p class="text-caption text-grey-7 q-mt-sm">{{ t('articleGroups.hint') }}</p>

    <q-banner v-if="failed" rounded class="bg-red-1 text-negative q-mt-md" role="alert">
      {{ t('articleGroups.loadFailed') }}
      <template #action>
        <q-btn flat color="negative" :label="t('common.retry')" @click="load" />
      </template>
    </q-banner>

    <q-dialog v-model="editorOpen">
      <q-card style="width: 420px; max-width: 95vw">
        <q-form @submit="save">
          <q-card-section class="text-h6">
            {{ editing ? t('articleGroups.edit') : t('articleGroups.add') }}
          </q-card-section>
          <q-card-section class="q-gutter-md">
            <q-input
              v-model="form.code"
              :label="t('articleGroups.code')"
              :rules="[required]"
              maxlength="50"
              outlined
              autofocus
            />
            <q-input
              v-model="form.name"
              :label="t('articleGroups.name')"
              :rules="[required]"
              maxlength="200"
              outlined
            />
            <q-toggle v-model="form.isActive" :label="t('articleGroups.active')" />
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
import type { QTableColumn } from 'quasar';
import { computed, onMounted, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { createArticleGroup, listArticleGroups, updateArticleGroup } from '@/api/generated/erp-api';
import type { ArticleGroupResponse } from '@/api/generated/model';
import { CorePermissions } from '@/router/permissions';
import { useAuthStore } from '@/stores/auth';

import { problemCode } from '../warehouse/stock-document-form';

const { t } = useI18n();
const auth = useAuthStore();

const rows = ref<ArticleGroupResponse[]>([]);
const loading = ref(false);
const failed = ref(false);
const canManage = computed(() => auth.can(CorePermissions.articleGroupsManage));
const required = (value: string) => value.trim() !== '' || t('validation.required');

const columns = computed<QTableColumn<ArticleGroupResponse>[]>(() => [
  { name: 'code', label: t('articleGroups.code'), field: 'code', align: 'left' },
  { name: 'name', label: t('articleGroups.name'), field: 'name', align: 'left' },
  {
    name: 'status',
    label: t('articleGroups.status'),
    field: (row) => (row.isActive ? t('articleGroups.active') : t('articleGroups.inactive')),
    align: 'left',
  },
  { name: 'actions', label: '', field: () => '', align: 'right' },
]);

async function load() {
  const companyId = auth.companyId;
  if (!companyId) {
    return;
  }

  loading.value = true;
  failed.value = false;
  try {
    rows.value = await listArticleGroups(companyId);
  } catch {
    failed.value = true;
  } finally {
    loading.value = false;
  }
}

const editorOpen = ref(false);
const editing = ref<ArticleGroupResponse | null>(null);
const form = ref({ code: '', name: '', isActive: true });
const saving = ref(false);
const saveError = ref<string | null>(null);

function openEditor(group: ArticleGroupResponse | null) {
  if (!canManage.value) {
    return;
  }

  editing.value = group;
  form.value = group
    ? { code: group.code, name: group.name, isActive: group.isActive }
    : { code: '', name: '', isActive: true };
  saveError.value = null;
  editorOpen.value = true;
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
      await updateArticleGroup(companyId, editing.value.id, form.value);
    } else {
      await createArticleGroup(companyId, form.value);
    }

    editorOpen.value = false;
    await load();
  } catch (error) {
    saveError.value =
      problemCode(error) === 'ArticleGroup.DuplicateCode'
        ? t('articleGroups.duplicateCode')
        : t('articleGroups.saveFailed');
  } finally {
    saving.value = false;
  }
}

onMounted(load);
watch(() => auth.companyId, load);
</script>

import { useAuthStore } from '@/stores/auth'
import { shareHeaders } from '@/features/graph/share'
import type {
  CreateCustomFieldDefinitionRequest,
  CustomFieldDefinition,
  CustomFieldValue,
  UpdateCustomFieldDefinitionRequest,
} from '@/types/notes'

export function useCustomFieldsApi() {
  const auth = useAuthStore()
  const id = encodeURIComponent
  const base = (topicId: string) => `/topics/${id(topicId)}/custom-fields`

  return {
    listDefinitions: (topicId: string, subjectId = '') =>
      auth.authorizedRequest<CustomFieldDefinition[]>(base(topicId), {
        headers: shareHeaders(subjectId),
      }),
    createDefinition: (topicId: string, input: CreateCustomFieldDefinitionRequest) =>
      auth.authorizedRequest<CustomFieldDefinition>(base(topicId), {
        method: 'POST',
        body: JSON.stringify(input),
      }),
    updateDefinition: (topicId: string, fieldId: string, input: UpdateCustomFieldDefinitionRequest) =>
      auth.authorizedRequest<CustomFieldDefinition>(`${base(topicId)}/${id(fieldId)}`, {
        method: 'PUT',
        body: JSON.stringify(input),
      }),
    removeDefinition: (topicId: string, fieldId: string) =>
      auth.authorizedRequest<void>(`${base(topicId)}/${id(fieldId)}`, {
        method: 'DELETE',
      }),
    listValues: (topicId: string, noteId: string, subjectId = '') =>
      auth.authorizedRequest<CustomFieldValue[]>(`${base(topicId)}/notes/${id(noteId)}/values`, {
        headers: shareHeaders(subjectId),
      }),
    setValue: (topicId: string, noteId: string, fieldId: string, value: string) =>
      auth.authorizedRequest<CustomFieldValue>(`${base(topicId)}/notes/${id(noteId)}/values/${id(fieldId)}`, {
        method: 'PUT',
        body: JSON.stringify({ value }),
      }),
    removeValue: (topicId: string, noteId: string, fieldId: string) =>
      auth.authorizedRequest<void>(`${base(topicId)}/notes/${id(noteId)}/values/${id(fieldId)}`, {
        method: 'DELETE',
      }),
  }
}

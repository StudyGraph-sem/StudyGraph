import { useAuthStore } from '@/stores/auth'
import { shareHeaders } from '@/features/graph/share'
import type { CreateNoteRequest, Note, UpdateNoteRequest } from '@/types/notes'

export function useNotesApi() {
  const auth = useAuthStore()
  const id = encodeURIComponent

  return {
    list: (topicId: string, subjectId = '') =>
      auth.authorizedRequest<Note[]>(`/topics/${id(topicId)}/notes`, {
        headers: shareHeaders(subjectId),
      }),
    get: (topicId: string, noteId: string, subjectId = '') =>
      auth.authorizedRequest<Note>(`/topics/${id(topicId)}/notes/${id(noteId)}`, {
        headers: shareHeaders(subjectId),
      }),
    create: (topicId: string, input: CreateNoteRequest) =>
      auth.authorizedRequest<Note>(`/topics/${id(topicId)}/notes`, {
        method: 'POST',
        body: JSON.stringify(input),
      }),
    update: (topicId: string, noteId: string, input: UpdateNoteRequest) =>
      auth.authorizedRequest<Note>(`/topics/${id(topicId)}/notes/${id(noteId)}`, {
        method: 'PUT',
        body: JSON.stringify(input),
      }),
    remove: (topicId: string, noteId: string) =>
      auth.authorizedRequest<void>(`/topics/${id(topicId)}/notes/${id(noteId)}`, {
        method: 'DELETE',
      }),
  }
}

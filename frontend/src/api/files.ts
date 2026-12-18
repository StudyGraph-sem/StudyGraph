import { useAuthStore } from '@/stores/auth'
import { shareHeaders } from '@/features/graph/share'
import type { FileAsset } from '@/types/notes'

export function useFilesApi() {
  const auth = useAuthStore()
  const id = encodeURIComponent

  function base(topicId: string, noteId: string) {
    return `/topics/${id(topicId)}/notes/${id(noteId)}/files`
  }

  return {
    list: (topicId: string, noteId: string, subjectId = '') =>
      auth.authorizedRequest<FileAsset[]>(base(topicId, noteId), {
        headers: shareHeaders(subjectId),
      }),
    upload: (topicId: string, noteId: string, file: File) => {
      const body = new FormData()
      body.append('file', file)
      return auth.authorizedRequest<FileAsset>(base(topicId, noteId), {
        method: 'POST',
        body,
      })
    },
    download: (topicId: string, noteId: string, fileId: string, subjectId = '') =>
      auth.authorizedRequest<Blob>(`${base(topicId, noteId)}/${id(fileId)}`, {
        headers: shareHeaders(subjectId),
      }, 'blob'),
    remove: (topicId: string, noteId: string, fileId: string) =>
      auth.authorizedRequest<void>(`${base(topicId, noteId)}/${id(fileId)}`, {
        method: 'DELETE',
      }),
  }
}

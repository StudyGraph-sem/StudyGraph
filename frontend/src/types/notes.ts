export interface Note {
  id: string
  topicId: string
  title: string
  content: string
  createdAt: string
  updatedAt: string
}

export interface CreateNoteRequest {
  title: string
  content: string
}

export type UpdateNoteRequest = CreateNoteRequest

export interface FileAsset {
  id: string
  fileName: string
  contentType: string
  sizeBytes: number
  createdAt: string
}

export type CustomFieldType = 'Text' | 'Number' | 'Boolean'

export interface CustomFieldDefinition {
  id: string
  topicId: string
  title: string
  type: CustomFieldType
}

export interface CreateCustomFieldDefinitionRequest {
  title: string
  type: CustomFieldType
}

export type UpdateCustomFieldDefinitionRequest = CreateCustomFieldDefinitionRequest

export interface CustomFieldValue {
  id: string
  customFieldDefinitionId: string
  noteId: string
  value: string
}

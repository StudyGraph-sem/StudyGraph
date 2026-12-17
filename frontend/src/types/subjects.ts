export type SubjectVisibility = 'private' | 'public' | 'unlisted'

export interface Subject {
  id: string
  title: string
  description: string | null
  visibility: SubjectVisibility
  canManage: boolean
}

export interface SubjectInput {
  title: string
  description: string | null
  visibility: SubjectVisibility
}

export interface RoadmapSummary {
  id: string
  subjectId: string
  title: string
  description: string | null
}

export interface RoadmapInput {
  title: string
  description: string | null
}

export interface RoadmapCopyResult {
  subject: Subject
  roadmap: RoadmapSummary
}

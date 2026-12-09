import type { GetApiTasksData, StudyTaskResponse } from '@/api/generated/types.gen'

export type {
  StudyTaskStatus as TaskStatus,
  StudyTaskPriority as TaskPriority,
  StudyTaskResponse as StudyTask,
  StudyTaskPageResponse as TaskPage,
  LearningScopeProgressResponse as ScopeProgress,
  LearningStatisticsResponse as LearningStatistics,
  StatisticsResponse as Statistics,
  ProgressReportResponse as ProgressReport,
  ProgressHistoryEventResponse as ProgressHistoryEvent,
  ProgressHistoryResponse as ProgressHistoryPage,
} from '@/api/generated/types.gen'

export type StudyTaskInput = Pick<StudyTaskResponse, 'title' | 'description' | 'priority' | 'dueAt'>
type TaskQuery = NonNullable<GetApiTasksData['query']>
export type TaskFilters = {
  [Key in keyof TaskQuery as Uncapitalize<Key>]: TaskQuery[Key]
} & { page: number; pageSize: number }

import { describe, expect, it } from 'vitest'
import { topicCard } from '@/features/graph/node-card'
import type { Topic } from '@/types/graph'

const topic: Topic = { id: 'a', roadmapId: 'r', title: 'Тема', importanceWeight: 1, description: null, level: 2, positionX: null, positionY: null, studyStatus: 'not_started', isCompleted: false }
function svg(value: string) { return decodeURIComponent(value.split(',')[1]!) }

describe('Карточка темы', () => {
  it('показывает статус и количество подтем', () => {
    expect(svg(topicCard(topic, 0, true))).toContain('Основная тема')
    expect(svg(topicCard(topic, 2, false))).toContain('2 подтемы')
    expect(svg(topicCard({ ...topic, studyStatus: 'in_progress' }, 0, false))).toContain('В процессе')
    expect(svg(topicCard({ ...topic, isCompleted: true }, 0, false))).toContain('Пройдена')
  })

  it('экранирует название темы в изображении', () => {
    const image = svg(topicCard({ ...topic, title: '<script>&' }, 0, false))
    expect(image).toContain('&lt;script&gt;&amp;')
    expect(image).not.toContain('<script>')
  })
})

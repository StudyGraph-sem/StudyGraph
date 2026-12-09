import type { Topic } from '@/types/graph'
import { levelColor } from './colors'

function escapeText(value: string): string {
  return value.replace(/[&<>"']/g, (character) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&apos;' })[character]!)
}

function childLabel(count: number): string {
  const last = count % 10
  const word = count % 100 >= 11 && count % 100 <= 14 ? 'подтем' : last === 1 ? 'подтема' : last >= 2 && last <= 4 ? 'подтемы' : 'подтем'
  return `${count} ${word}`
}

export function topicCard(topic: Topic, children: number, root: boolean): string {
  const characters = Array.from(topic.title)
  const truncated = characters.length > 21 ? `${characters.slice(0, 20).join('')}…` : topic.title
  const title = topic.isCompleted ? `✓ ${truncated}` : truncated
  const caption = topic.isCompleted ? 'Пройдена' : root ? 'Основная тема' : children ? childLabel(children) : topic.studyStatus === 'in_progress' ? 'В процессе' : 'Не начата'
  const text = root ? '#ffffff' : '#242424'
  const muted = root ? '#d2d2d2' : '#999999'
  const stripe = root ? '' : `<rect width="5" height="64" fill="${levelColor(topic.level)}" clip-path="url(#card)"/>`
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="180" height="64" viewBox="0 0 180 64"><defs><clipPath id="card"><rect width="180" height="64" rx="11"/></clipPath></defs><rect width="180" height="64" rx="11" fill="${root ? '#292929' : '#ffffff'}"/>${stripe}<text x="15" y="27" font-family="Arial,sans-serif" font-size="13" font-weight="bold" fill="${text}">${escapeText(title)}</text><text x="15" y="45" font-family="Arial,sans-serif" font-size="11" fill="${muted}">${caption}</text></svg>`
  return `data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}`
}

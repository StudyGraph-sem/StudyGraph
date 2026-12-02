export function levelColor(level: number | null): string {
  if (level === null) return '#eeeeec'
  if (level === 1) return '#d9e7ef'
  if (level === 2) return '#deeee5'
  if (level === 3) return '#f4e5cf'

  const hue = (level * 137.508) % 360
  const saturation = 0.38
  const lightness = 0.87
  const chroma = (1 - Math.abs(2 * lightness - 1)) * saturation
  const segment = hue / 60
  const second = chroma * (1 - Math.abs((segment % 2) - 1))
  const base = segment < 1 ? [chroma, second, 0] : segment < 2 ? [second, chroma, 0] : segment < 3 ? [0, chroma, second] : segment < 4 ? [0, second, chroma] : segment < 5 ? [second, 0, chroma] : [chroma, 0, second]
  const offset = lightness - chroma / 2
  return `#${base.map((component) => Math.round((component + offset) * 255).toString(16).padStart(2, '0')).join('')}`
}

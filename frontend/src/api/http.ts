export class ApiError extends Error {
  constructor(
    public status: number,
    message: string,
  ) {
    super(message)
  }
}

export type ResponseKind = 'json' | 'blob'

export async function request<T>(
  path: string,
  options: RequestInit = {},
  kind: ResponseKind = 'json',
): Promise<T> {
  const headers = new Headers(options.headers)
  headers.set('X-StudyGraph-CSRF', '1')
  if (options.body && !(options.body instanceof FormData) && !headers.has('Content-Type'))
    headers.set('Content-Type', 'application/json')
  let response: Response
  try {
    response = await fetch(`/api${path}`, {
      ...options,
      headers,
      credentials: 'include',
      cache: 'no-store',
    })
  } catch {
    throw new ApiError(
      0,
      'Не удалось связаться с сервером. Проверьте подключение и повторите попытку.',
    )
  }
  if (!response.ok) {
    const messages: Record<number, string> = {
      400: 'Проверьте введённые данные.',
      401: 'Неверный email или пароль, либо сессия завершена.',
      403: 'Доступ запрещён. Проверьте адрес сайта и повторите попытку.',
      404: 'Запрошенные данные не найдены.',
      409: path.startsWith('/auth/')
        ? 'Пользователь с таким email уже зарегистрирован.'
        : 'Изменение конфликтует с текущими данными. Обновите страницу.',
      429: 'Слишком много попыток. Подождите минуту и попробуйте снова.',
    }
    let detail = ''
    if (response.status === 400) {
      const problem: unknown = await response.json().catch(() => null)
      if (
        problem &&
        typeof problem === 'object' &&
        'errors' in problem &&
        problem.errors &&
        typeof problem.errors === 'object'
      ) {
        detail = Object.values(problem.errors)
          .flat()
          .filter((value): value is string => typeof value === 'string')
          .join(' ')
          .slice(0, 1000)
      }
    }
    throw new ApiError(
      response.status,
      detail || messages[response.status] || 'Сервис временно недоступен. Попробуйте позже.',
    )
  }
  if (response.status === 204) return undefined as T
  return (kind === 'blob' ? await response.blob() : await response.json()) as T
}

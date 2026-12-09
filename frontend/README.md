# frontend

This template should help get you started developing with Vue 3 in Vite.

## Recommended IDE Setup

[VS Code](https://code.visualstudio.com/) + [Vue (Official)](https://marketplace.visualstudio.com/items?itemName=Vue.volar) (and disable Vetur).

## Recommended Browser Setup

- Chromium-based browsers (Chrome, Edge, Brave, etc.):
  - [Vue.js devtools](https://chromewebstore.google.com/detail/vuejs-devtools/nhdogjmejiglipccpnnnanhbledajbpd)
  - [Turn on Custom Object Formatter in Chrome DevTools](http://bit.ly/object-formatters)
- Firefox:
  - [Vue.js devtools](https://addons.mozilla.org/en-US/firefox/addon/vue-js-devtools/)
  - [Turn on Custom Object Formatter in Firefox DevTools](https://fxdx.dev/firefox-devtools-custom-object-formatters/)

## Type Support for `.vue` Imports in TS

TypeScript cannot handle type information for `.vue` imports by default, so we replace the `tsc` CLI with `vue-tsc` for type checking. In editors, we need [Volar](https://marketplace.visualstudio.com/items?itemName=Vue.volar) to make the TypeScript language service aware of `.vue` types.

## Customize configuration

See [Vite Configuration Reference](https://vite.dev/config/).

## Project Setup

```sh
npm install
```

### Compile and Hot-Reload for Development

```sh
npm run dev
```

### Type-Check, Compile and Minify for Production

```sh
npm run build
```

### Run Unit Tests with [Vitest](https://vitest.dev/)

```sh
npm run test:unit
```

### Lint with [ESLint](https://eslint.org/)

```sh
npm run lint
```

### Типы API и уведомления

Типы авторизации, задач, статистики, отчётов, истории и уведомлений берутся из `src/api/generated/types.gen.ts`. Файл создаётся из снимка реальной OpenAPI-схемы `openapi/studygraph.json`. HTTP-клиент, refresh сессии и обработка ошибок остаются общими.

После изменения backend запустите backend и `npm run dev`, затем в другом терминале frontend выполните `npm run api:pull`. Команда обновит снимок и типы. Адрес схемы можно задать переменной `STUDYGRAPH_OPENAPI_URL`; по умолчанию используется `https://localhost:7138/openapi/v1.json`. Проверка сертификатов включена.

`npm run api:generate` повторно создаёт типы из сохранённого снимка без запущенного backend. `npm run api:check` проверяет совпадение типов со снимком и автоматически выполняется при сборке. Снимок и сгенерированные типы сохраняются в Git; редактировать типы вручную не следует.

Уведомления о дедлайнах находятся на `/notifications`, настройки — в профиле. Напоминания внутри сайта включены по умолчанию: backend раз в минуту проверяет незавершённые задачи со сроком в ближайшие 24 часа. Email и push не используются. Миграция `AddDeadlineNotifications` добавляет таблицы настроек и напоминаний в PostgreSQL. Для тестового хоста фоновую проверку можно отключить настройкой `Notifications:WorkerEnabled=false`.

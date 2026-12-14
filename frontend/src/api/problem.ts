import type { HttpValidationProblemDetails } from './generated'

/**
 * A response with an error status. `body` is what came with it: problem details (RFC 9457) from
 * the API, or anything else from a proxy in between.
 */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly body: unknown,
  ) {
    super(`The API answered with status ${status}.`)
    this.name = 'ApiError'
  }
}

/**
 * The error interceptor of the generated client (see main.ts): a response with an error status
 * becomes an ApiError. Without a response (no connection, or a cancelled request) the error stays.
 */
export function toApiError(error: unknown, response: Response | undefined): unknown {
  return response && !response.ok ? new ApiError(response.status, error) : error
}

/** The messages to show for a failed request. */
export function errorMessages(error: unknown): string[] {
  if (!(error instanceof ApiError)) return ['The API could not be reached.']
  if (!isProblem(error.body)) return [error.message]
  // A 400 names the wrong query parameters, e.g. { "pageSize": ["Must be from 1 to 100."] }.
  const invalid = Object.entries(error.body.errors ?? {}).flatMap(([name, messages]) =>
    messages.map((message) => `${name}: ${message}`),
  )
  return invalid.length > 0 ? invalid : [error.body.title ?? error.message]
}

// Problem details are a JSON object; a proxy may answer with text or HTML instead.
function isProblem(body: unknown): body is HttpValidationProblemDetails {
  return typeof body === 'object' && body !== null
}

export interface SoapFaultErrorOptions {
  correlationId?: string
  httpStatus?: number
}

export class SoapFaultError extends Error {
  readonly code: string
  readonly correlationId?: string
  readonly httpStatus?: number

  constructor(code: string, message: string, options: SoapFaultErrorOptions = {}) {
    super(message)
    this.name = 'SoapFaultError'
    this.code = code
    this.correlationId = options.correlationId
    this.httpStatus = options.httpStatus
  }
}

export function isSoapFaultError(error: unknown): error is SoapFaultError {
  return error instanceof SoapFaultError
}

export function errorMessage(error: unknown): string {
  if (error instanceof Error && error.message) {
    return error.message
  }

  return 'An unexpected error occurred.'
}

export function describeError(error: unknown): { code: string; message: string; correlationId?: string } {
  if (error instanceof SoapFaultError) {
    return { code: error.code, message: error.message, correlationId: error.correlationId }
  }

  return {
    code: 'UNEXPECTED_ERROR',
    message: errorMessage(error),
  }
}

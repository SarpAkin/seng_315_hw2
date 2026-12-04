import { SoapFaultError } from './errors'

const XML_ENTITIES: Record<string, string> = {
  '&': '&amp;',
  '<': '&lt;',
  '>': '&gt;',
  '"': '&quot;',
  "'": '&apos;',
}

export function escapeXml(value: string): string {
  return value.replace(/[&<>"']/g, (character) => XML_ENTITIES[character] ?? character)
}

export function parseXml(text: string): Document {
  const document = new DOMParser().parseFromString(text, 'text/xml')
  const root = document.documentElement

  if (!root) {
    throw new SoapFaultError('INVALID_RESPONSE', 'The server returned an empty response.')
  }

  const hasParserError =
    root.localName === 'parsererror' ||
    Array.from(document.getElementsByTagName('*')).some((element) => element.localName === 'parsererror')

  if (hasParserError) {
    throw new SoapFaultError('INVALID_RESPONSE', 'The server returned malformed XML.')
  }

  return document
}

export function firstByLocalName(root: ParentNode, localName: string): Element | null {
  return Array.from(root.querySelectorAll('*')).find((element) => element.localName === localName) ?? null
}

export function directChildren(parent: Element, localName: string): Element[] {
  return Array.from(parent.children).filter((element) => element.localName === localName)
}

export function childText(parent: Element, localName: string): string | null {
  const child = Array.from(parent.children).find((element) => element.localName === localName)
  return child?.textContent?.trim() ?? null
}

export function childNumber(parent: Element, localName: string): number {
  const raw = childText(parent, localName)
  const value = raw === null || raw === '' ? Number.NaN : Number(raw)

  if (!Number.isFinite(value)) {
    throw new SoapFaultError(
      'INVALID_RESPONSE',
      `The server response contained an invalid numeric value for '${localName}'.`,
    )
  }

  return value
}

export function requiredText(parent: Element, localName: string): string {
  const value = childText(parent, localName)

  if (value === null) {
    throw new SoapFaultError(
      'INVALID_RESPONSE',
      `The server response did not contain the expected '${localName}' field.`,
    )
  }

  return value
}

export function optionalText(parent: Element, localName: string): string | undefined {
  const value = childText(parent, localName)
  return value === null || value === '' ? undefined : value
}

export function requiredDate(parent: Element, localName: string): string {
  const value = requiredText(parent, localName)
  const parsed = new Date(value)

  if (Number.isNaN(parsed.getTime())) {
    throw new SoapFaultError(
      'INVALID_RESPONSE',
      `The server response contained an invalid date for '${localName}'.`,
    )
  }

  return parsed.toISOString()
}


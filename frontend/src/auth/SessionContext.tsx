import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from 'react'
import { useNavigate } from 'react-router-dom'
import {
  createCustomer as createCustomerRequest,
  getCustomer,
  login as loginRequest,
  updateCustomer as updateCustomerRequest,
} from '../api/customerService'
import {
  ACCESS_TOKEN_STORAGE_KEY,
  CUSTOMER_STORAGE_KEY,
  TOKEN_EXPIRES_AT_STORAGE_KEY,
} from '../api/config'
import { errorMessage, isSoapFaultError } from '../api/errors'
import type { CreateCustomerInput, Customer, LoginResult, UpdateCustomerInput } from '../api/types'
import { subscribeToSessionExpired } from './sessionEvents'

interface SessionValue {
  customer: Customer | null
  booting: boolean
  bootError: string | null
  retryBootstrap: () => void
  login: (email: string, password: string) => Promise<Customer>
  createCustomer: (input: CreateCustomerInput) => Promise<Customer>
  updateCustomer: (input: UpdateCustomerInput) => Promise<Customer>
  logout: () => void
}

const SessionContext = createContext<SessionValue | null>(null)

const SESSION_CLEARING_FAULT_CODES = new Set([
  'CUSTOMER_NOT_FOUND',
  'VALIDATION_ERROR',
  'UNAUTHENTICATED',
  'FORBIDDEN',
])

function clearStoredSession(): void {
  localStorage.removeItem(CUSTOMER_STORAGE_KEY)
  localStorage.removeItem(ACCESS_TOKEN_STORAGE_KEY)
  localStorage.removeItem(TOKEN_EXPIRES_AT_STORAGE_KEY)
}

function storeSession(result: LoginResult): void {
  localStorage.setItem(CUSTOMER_STORAGE_KEY, result.customer.customerId)
  localStorage.setItem(ACCESS_TOKEN_STORAGE_KEY, result.accessToken)
  localStorage.setItem(TOKEN_EXPIRES_AT_STORAGE_KEY, result.expiresAtUtc)
}

function isExpired(expiresAtUtc: string): boolean {
  const expiresAt = Date.parse(expiresAtUtc)
  return Number.isNaN(expiresAt) || expiresAt <= Date.now()
}

export function SessionProvider({ children }: { children: ReactNode }) {
  const navigate = useNavigate()
  const [customer, setCustomer] = useState<Customer | null>(null)
  const [booting, setBooting] = useState(true)
  const [bootError, setBootError] = useState<string | null>(null)
  const [bootAttempt, setBootAttempt] = useState(0)

  useEffect(() => {
    const storedCustomerId = localStorage.getItem(CUSTOMER_STORAGE_KEY)
    const storedToken = localStorage.getItem(ACCESS_TOKEN_STORAGE_KEY)
    const storedExpiresAt = localStorage.getItem(TOKEN_EXPIRES_AT_STORAGE_KEY)

    if (!storedCustomerId || !storedToken || !storedExpiresAt || isExpired(storedExpiresAt)) {
      clearStoredSession()
      setCustomer(null)
      setBooting(false)
      return
    }

    let cancelled = false
    setBooting(true)
    setBootError(null)

    getCustomer(storedCustomerId)
      .then((restoredCustomer) => {
        if (!cancelled) {
          setCustomer(restoredCustomer)
        }
      })
      .catch((error: unknown) => {
        if (cancelled) {
          return
        }

        if (isSoapFaultError(error) && SESSION_CLEARING_FAULT_CODES.has(error.code)) {
          clearStoredSession()
          setCustomer(null)
          return
        }

        setBootError(errorMessage(error))
      })
      .finally(() => {
        if (!cancelled) {
          setBooting(false)
        }
      })

    return () => {
      cancelled = true
    }
  }, [bootAttempt])

  useEffect(() => {
    return subscribeToSessionExpired(() => {
      clearStoredSession()
      setCustomer(null)
      navigate('/login')
    })
  }, [navigate])

  const retryBootstrap = useCallback(() => {
    setBootAttempt((attempt) => attempt + 1)
  }, [])

  const login = useCallback(
    async (email: string, password: string) => {
      const result = await loginRequest(email, password)
      storeSession(result)
      setCustomer(result.customer)
      navigate('/')
      return result.customer
    },
    [navigate],
  )

  const createCustomer = useCallback(
    async (input: CreateCustomerInput) => {
      await createCustomerRequest(input)
      // Reuse the login path so registration and the immediate sign-in share storage logic.
      return login(input.email, input.password)
    },
    [login],
  )

  const updateCustomer = useCallback(async (input: UpdateCustomerInput) => {
    const updatedCustomer = await updateCustomerRequest(input)
    setCustomer(updatedCustomer)
    localStorage.setItem(CUSTOMER_STORAGE_KEY, updatedCustomer.customerId)
    return updatedCustomer
  }, [])

  const logout = useCallback(() => {
    clearStoredSession()
    setCustomer(null)
    navigate('/login')
  }, [navigate])

  const value = useMemo<SessionValue>(
    () => ({
      customer,
      booting,
      bootError,
      retryBootstrap,
      login,
      createCustomer,
      updateCustomer,
      logout,
    }),
    [customer, booting, bootError, retryBootstrap, login, createCustomer, updateCustomer, logout],
  )

  return <SessionContext.Provider value={value}>{children}</SessionContext.Provider>
}

export function useSession(): SessionValue {
  const context = useContext(SessionContext)

  if (!context) {
    throw new Error('useSession must be used inside a SessionProvider.')
  }

  return context
}

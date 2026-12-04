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
import { CUSTOMER_STORAGE_KEY } from '../api/config'
import { errorMessage, isSoapFaultError } from '../api/errors'
import type { CreateCustomerInput, Customer, UpdateCustomerInput } from '../api/types'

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

function clearStoredSession(): void {
  localStorage.removeItem(CUSTOMER_STORAGE_KEY)
}

export function SessionProvider({ children }: { children: ReactNode }) {
  const navigate = useNavigate()
  const [customer, setCustomer] = useState<Customer | null>(null)
  const [booting, setBooting] = useState(true)
  const [bootError, setBootError] = useState<string | null>(null)
  const [bootAttempt, setBootAttempt] = useState(0)

  useEffect(() => {
    const storedCustomerId = localStorage.getItem(CUSTOMER_STORAGE_KEY)

    if (!storedCustomerId) {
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

        if (
          isSoapFaultError(error) &&
          (error.code === 'CUSTOMER_NOT_FOUND' || error.code === 'VALIDATION_ERROR')
        ) {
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

  const retryBootstrap = useCallback(() => {
    setBootAttempt((attempt) => attempt + 1)
  }, [])

  const login = useCallback(
    async (email: string, password: string) => {
      const nextCustomer = await loginRequest(email, password)
      setCustomer(nextCustomer)
      localStorage.setItem(CUSTOMER_STORAGE_KEY, nextCustomer.customerId)
      navigate('/')
      return nextCustomer
    },
    [navigate],
  )

  const createCustomer = useCallback(
    async (input: CreateCustomerInput) => {
      const nextCustomer = await createCustomerRequest(input)
      setCustomer(nextCustomer)
      localStorage.setItem(CUSTOMER_STORAGE_KEY, nextCustomer.customerId)
      navigate('/')
      return nextCustomer
    },
    [navigate],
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

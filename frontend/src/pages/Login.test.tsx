import { render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import Login from './Login'

it('renders login form with forgot-password link', () => {
  render(<MemoryRouter><Login onLogin={() => {}} /></MemoryRouter>)
  expect(screen.getByLabelText('Email')).toBeInTheDocument()
  expect(screen.getByLabelText('Password')).toBeInTheDocument()
  expect(screen.getByText('Forgot your password?')).toBeInTheDocument()
})

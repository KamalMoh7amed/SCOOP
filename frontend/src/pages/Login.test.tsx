import { render, screen } from '@testing-library/react'
import Login from './Login'

it('renders login form', () => {
  render(<Login onLogin={() => {}} />)
  expect(screen.getByLabelText('Email')).toBeInTheDocument()
  expect(screen.getByLabelText('Password')).toBeInTheDocument()
})

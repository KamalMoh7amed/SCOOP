import { render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import QuizResult from './QuizResult'

it('shows score, percentage and breakdown', () => {
  render(
    <MemoryRouter>
      <QuizResult r={{ finished: true, score: 2, total: 3, correct: 2, wrong: 0, unanswered: 1, percent: 71.4, secondsTaken: 95, exitCount: 3 }} />
    </MemoryRouter>,
  )
  expect(screen.getByText('2 / 3 (71.4%)')).toBeInTheDocument()
  expect(screen.getByText('Unanswered: 1')).toBeInTheDocument()
  expect(screen.getByText('Correct: 2')).toBeInTheDocument()
  expect(screen.getByText(/exits recorded: 3/)).toBeInTheDocument()
  expect(screen.getByText(/1:35/)).toBeInTheDocument()
})

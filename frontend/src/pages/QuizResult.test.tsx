import { render, screen } from '@testing-library/react'
import QuizResult from './QuizResult'

it('shows score, percentage and breakdown', () => {
  render(<QuizResult r={{ finished: true, score: 2, total: 3, correct: 2, wrong: 0, unanswered: 1, percent: 67, exitCount: 3 }} />)
  expect(screen.getByText('2 / 3 (67%)')).toBeInTheDocument()
  expect(screen.getByText('Unanswered: 1')).toBeInTheDocument()
  expect(screen.getByText('Correct: 2')).toBeInTheDocument()
  expect(screen.getByText(/exits recorded: 3/)).toBeInTheDocument()
})

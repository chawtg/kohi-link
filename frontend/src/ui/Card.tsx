import type { HTMLAttributes, ReactNode } from 'react'

type CardProps = HTMLAttributes<HTMLElement> & {
  as?: 'section' | 'article' | 'div'
  children: ReactNode
}

export default function Card({ as = 'div', children, className, ...props }: CardProps) {
  const Component = as
  return (
    <Component className={`ui-card${className ? ` ${className}` : ''}`} {...props}>
      {children}
    </Component>
  )
}

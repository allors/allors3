import { RoleType } from '@allors/system/workspace/meta';
import { ParameterizablePredicateBase } from './parameterizable-predicate';

/**
 * The string role matches the pattern in `value`, or in the argument that `parameter` names. In a
 * pattern `%` stands for any run of characters and `_` for one character. A backslash makes the
 * character after it stand for itself, and a backslash at the end of the pattern stands for itself.
 */
export interface Like extends ParameterizablePredicateBase {
  kind: 'Like';
  roleType: RoleType;
  value?: string;
}

/**
 * Gives the pattern that matches the text itself: the text with a backslash before every
 * backslash, `%` and `_`. Use it for text that a user typed, and put `%` around the result to find
 * the text anywhere in a value.
 */
export function escapeLike(text: string): string {
  return text.replace(/[\\%_]/g, '\\$&');
}

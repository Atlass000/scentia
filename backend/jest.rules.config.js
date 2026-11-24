/** Security rules tests: run inside the Firestore emulator (npm run test:rules). */
module.exports = {
  preset: 'ts-jest',
  testEnvironment: 'node',
  roots: ['<rootDir>/test/rules'],
  testMatch: ['**/*.test.ts'],
  testTimeout: 20000,
};

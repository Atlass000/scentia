/** Contract tests against the real source APIs (network required). */
module.exports = {
  preset: 'ts-jest',
  testEnvironment: 'node',
  roots: ['<rootDir>/test/contract'],
  testMatch: ['**/*.contract.test.ts'],
  testTimeout: 60000,
};

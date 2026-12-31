# Changelog

What changed in this project, newest first. The layout follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

No version has been released yet. The earlier entries are taken from the commits and listed by the day of each commit.

## Unreleased

### Added

- Tests for a caller who hangs up, also during a trial call, and for the wait named when every provider is paused
- A test that the next provider is not called when a failed call used up the budget
- A test that a refused request does not use up the refill
- Tests for applications and requests at their limits
- A test that an answer saved again is not removed with its older copy
- A test that a refusal is recorded with its reason and an unknown key is not
- Page tests for a line that answers after another failed, a budget that runs out after a failed call, and the wording for each state of a provider
- `CHANGELOG.md`, `CONTRIBUTING.md` and `SECURITY.md`

## 2026-12-31

### Changed

- The project has its own look and new pictures

## 2026-12-30

### Added

- A research paper about this project, linked from the documentation

### Changed

- The site is rebuilt as a dashboard with its documentation inside
- The site is uploaded and published in separate jobs, and the shared design files are updated
- Generated documentation pages are left out of the search for repeated code

## 2026-12-29

### Added

- The gateway, its server, the browser demo, the tests and the measurements
- A lock file that is held for the database
- A test of the Claude settings
- The measured results in the README

### Changed

- Workflow logs are saved without force
- Each workflow job has only the permissions it needs
- The burst in the measurements is harder, with callers that keep trying, and the warm-up is longer
- The latest measurements are saved
- Error messages stay on the page, and the page asks before it removes an application
- Publishing is a step of the Measure workflow
- The links go to the project's own address

### Fixed

- Two tests
- The database and the dashboard are found from the settings folder
- An empty message is explained instead of failing
- The numbers show on small screens
- Buttons have a type

# Dependabot alert 60 and Pillow ImageMath

The alert covers the Pillow 13.0.0 pin in the Python marketing tooling. The
affected operations are integer division and modulo through Pillow's ImageMath
API. Pillow 13.0.0 is the latest stable PyPI release as of 2026-12-22.
[GitHub advisory](https://github.com/advisories/GHSA-rr9w-vmjp-9cg9) · [PyPI release history](https://pypi.org/project/pillow/#history)

The marketing scripts and their inline Python use Pillow for image reading,
conversion, resizing, drawing, and compositing. Source review found no use of
ImageMath or its native module in the application or in the marketing workflow.
The distributed desktop and Android applications do not depend on Pillow.

Marketing CI rejects source references to the affected module in the marketing
scripts, including inline Python in capture wrappers. Keep the Dependabot
alert open for a stable upstream update. When a patched PyPI release is
available, update the pin and verify marketing generation and its recorded
assets before removing this check.

"""Reserve named media work files without overwriting or deleting existing content."""

from contextlib import contextmanager


@contextmanager
def reserved_files(paths):
    """Exclusively create work files and clean up only files reserved by this invocation."""
    owned = []
    try:
        for path in paths:
            try:
                with path.open("xb"):
                    pass
            except FileExistsError as error:
                raise ValueError(f"Working file already exists; preserving it: {path}") from error
            owned.append(path)
        yield
    finally:
        for path in reversed(owned):
            try:
                path.unlink()
            except FileNotFoundError:
                pass

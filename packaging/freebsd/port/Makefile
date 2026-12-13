PORTNAME=	oranglauncher
DISTVERSION=	10.1.0
CATEGORIES=	games python

MAINTAINER=	adasjusk@oranges.lt
COMMENT=	Modular Minecraft launcher with modpack and profile management
WWW=		https://oranges.lt

LICENSE=	GPLv3+
LICENSE_FILE=	${WRKSRC}/LICENSE

ONLY_FOR_ARCHS=		amd64 aarch64
ONLY_FOR_ARCHS_REASON=	requires Qt6/PySide6 desktop runtime and OpenJDK/LWJGL support

RUN_DEPENDS=	${PYTHON_PKGNAMEPREFIX}cryptography>0:security/py-cryptography@${PY_FLAVOR} \
		${PYTHON_PKGNAMEPREFIX}pyside6>0:devel/pyside6@${PY_FLAVOR} \
		${PYTHON_PKGNAMEPREFIX}pysocks>0:net/py-pysocks@${PY_FLAVOR} \
		${PYTHON_PKGNAMEPREFIX}requests>0:www/py-requests@${PY_FLAVOR} \
		xdg-open:devel/xdg-utils

USES=		desktop-file-utils python:3.11+ shared-mime-info
USE_GITHUB=	yes
GH_ACCOUNT=	Orang-Studio
GH_PROJECT=	OrangLaunch

NO_ARCH=	yes
NO_BUILD=	yes
PORTDATA=	*

SUB_FILES=	oranglauncher
SUB_LIST=	PYTHON_CMD=${PYTHON_CMD}

OPTIONS_DEFINE=		OPENJDK21 SYSTEM_NATIVES
OPTIONS_DEFAULT=	OPENJDK21 SYSTEM_NATIVES

OPENJDK21_DESC=		Install OpenJDK 21 runtime for modern Minecraft versions
OPENJDK21_RUN_DEPENDS=	${LOCALBASE}/openjdk21/bin/java:java/openjdk21

SYSTEM_NATIVES_DESC=		Install system GLFW and OpenAL-Soft libraries
SYSTEM_NATIVES_RUN_DEPENDS=	libglfw.so:graphics/glfw \
				libopenal.so:audio/openal-soft

do-install:
	@${MKDIR} ${STAGEDIR}${DATADIR} \
		${STAGEDIR}${PREFIX}/share/applications \
		${STAGEDIR}${PREFIX}/share/mime/packages \
		${STAGEDIR}${PREFIX}/share/icons/hicolor/256x256/apps
	${INSTALL_DATA} ${WRKSRC}/launcher.py ${STAGEDIR}${DATADIR}/launcher.py
	(cd ${WRKSRC} && ${COPYTREE_SHARE} oranglauncher ${STAGEDIR}${DATADIR})
	${INSTALL_SCRIPT} ${WRKDIR}/oranglauncher ${STAGEDIR}${PREFIX}/bin/oranglauncher
	${INSTALL_DATA} ${WRKSRC}/packaging/assets/oranglauncher.desktop \
		${STAGEDIR}${PREFIX}/share/applications/oranglauncher.desktop
	${INSTALL_DATA} ${WRKSRC}/packaging/assets/oranglauncher-mime.xml \
		${STAGEDIR}${PREFIX}/share/mime/packages/oranglauncher.xml
	${INSTALL_DATA} ${WRKSRC}/oranglauncher/images/orange.png \
		${STAGEDIR}${PREFIX}/share/icons/hicolor/256x256/apps/oranglauncher.png

.include <bsd.port.mk>

import { useTranslations } from "next-intl";
import { MessagePage } from "@/components/message-page";
import { Button } from "@/components/ui/button";
import { Link } from "@/i18n/navigation";

export default function BusinessNotFound() {
  const t = useTranslations();

  return (
    <MessagePage
      title={t("notFound.businessTitle")}
      text={t("notFound.businessText")}
    >
      <Button asChild>
        <Link href="/">{t("common.home")}</Link>
      </Button>
    </MessagePage>
  );
}
